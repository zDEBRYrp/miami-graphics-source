using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class PlaceBuildShadow
{
	public sealed class Ticket
	{
		internal string Place = "";

		internal string CoreDir = "";

		internal string Recipe = "";

		internal string? Snap;

		internal string? SnapError;

		internal Stopwatch? PackClock;

		internal string Dir = "";
	}

	public const string WorkAlgo = "mapping-work/7";

	public const string WorkSources = "1b03cb2198d79072";

	private static readonly SemaphoreSlim Slots = new SemaphoreSlim(1);

	private static readonly object Gate = new object();

	private static readonly List<Task> Running = new List<Task>();

	private static string? _tripped;

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5.0);

	internal static string Root => _rootOverride ?? AppDataRoot.Dir("scene-shadow");

	public static bool Off
	{
		get
		{
			if (PlaceBuildShadowSwitch.DisabledReason() == null)
			{
				return _tripped != null;
			}
			return true;
		}
	}

	public static Ticket? Begin(string place, string coreDir, string recipeJson)
	{
		try
		{
			if (Off)
			{
				return null;
			}
			return new Ticket
			{
				Place = place,
				CoreDir = coreDir,
				Recipe = recipeJson,
				Dir = Path.Combine(Path.GetTempPath(), "mg_place_shadow", Guid.NewGuid().ToString("N").Substring(0, 12))
			};
		}
		catch
		{
			return null;
		}
	}

	public static void BeforePack(Ticket? t, string tmp)
	{
		if (t == null)
		{
			return;
		}
		try
		{
			string text = Path.Combine(t.Dir, "work");
			foreach (string item in Directory.EnumerateFiles(tmp, "*", SearchOption.AllDirectories))
			{
				string text2 = Path.Combine(text, Path.GetRelativePath(tmp, item));
				Directory.CreateDirectory(Path.GetDirectoryName(text2));
				if (!CreateHardLinkW(text2, item, IntPtr.Zero))
				{
					t.SnapError = "place.snap_link";
					return;
				}
			}
			t.Snap = text;
		}
		catch (Exception ex)
		{
			t.SnapError = "place.snap: " + ex.GetType().Name;
		}
		finally
		{
			t.PackClock = Stopwatch.StartNew();
		}
	}

	public static void Finish(Ticket? t, byte[]? mgRpf, string? mgError)
	{
		if (t == null)
		{
			return;
		}
		try
		{
			long mgMs = t.PackClock?.ElapsedMilliseconds ?? (-1);
			WorldShadowRecord rec = new WorldShadowRecord
			{
				Op = "place.build",
				Name = t.Place,
				MgMs = mgMs,
				MgError = mgError
			};
			if (mgError != null || mgRpf == null)
			{
				rec.Result = "skipped";
				rec.Key = "place.mg_failed";
				Write(rec);
				TryDelete(t.Dir);
				return;
			}
			if (t.Snap == null)
			{
				rec.Result = "skipped";
				rec.Key = t.SnapError ?? "place.no_snapshot";
				Write(rec);
				TryDelete(t.Dir);
				return;
			}
			string mgSha = Convert.ToHexString(SHA256.HashData(mgRpf)).ToLowerInvariant();
			long mgLen = mgRpf.Length;
			Task task = Task.Run(async () =>
			{
				try
				{
					await Compare(t, rec, mgSha, mgLen).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (Exception ex)
				{
					rec.Result = "error";
					rec.Key = "place.exception";
					rec.Detail = ex.GetType().Name + ": " + ex.Message;
				}
				finally
				{
					TryDelete(t.Dir);
					Write(rec);
				}
			});
			lock (Gate)
			{
				Running.Add(task);
			}
			task.ContinueWith((Task _) =>
			{
				lock (Gate)
				{
					Running.Remove(task);
				}
			}, TaskScheduler.Default);
		}
		catch
		{
		}
	}

	private static object[] Steps(string coreDir, string recipe)
	{
		return new object[3]
		{
			new Dictionary<string, object>
			{
				["name"] = "base",
				["kind"] = "source",
				["dir"] = coreDir,
				["algo"] = "core/1"
			},
			new Dictionary<string, object>
			{
				["name"] = "work",
				["kind"] = "external",
				["after"] = new string[1] { "base" },
				["algo"] = "mapping-work/7",
				["text"] = new string[1] { recipe }
			},
			new Dictionary<string, object>
			{
				["name"] = "pack",
				["kind"] = "pack",
				["after"] = new string[1] { "work" },
				["algo"] = "pack/1"
			}
		};
	}

	public static bool TryPrimary(string place, string coreDir, string recipeJson, out byte[]? rpf)
	{
		rpf = null;
		if (!CorePrimary.On("place_build") || _tripped != null)
		{
			return false;
		}
		WorldShadowRecord worldShadowRecord = new WorldShadowRecord
		{
			Op = "place.build",
			Name = place,
			Note = "основной путь ядра"
		};
		string text = Path.Combine(Path.GetTempPath(), "mg_place_primary", Guid.NewGuid().ToString("N").Substring(0, 12));
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				worldShadowRecord.Result = "core_unavailable";
				worldShadowRecord.Key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				Write(worldShadowRecord);
				CorePrimary.Log("place_build", worldShadowRecord);
				return false;
			}
			worldShadowRecord.CoreVersion = CoreReduxDll.BuildOf(core);
			string root = Root;
			Directory.CreateDirectory(root);
			object[] value = Steps(coreDir, recipeJson);
			using CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(Timeout);
			Stopwatch stopwatch = Stopwatch.StartNew();
			MgCoreResult result = core.RunAsync("place.plan", new Dictionary<string, object>
			{
				["root"] = root,
				["place"] = place,
				["steps"] = value
			}, null, cancellationTokenSource.Token).GetAwaiter().GetResult();
			if (!result.Ok)
			{
				Refused(worldShadowRecord, result, "place.plan");
				worldShadowRecord.Detail += "; путь C#";
				Write(worldShadowRecord);
				CorePrimary.Log("place_build", worldShadowRecord);
				return false;
			}
			if (!result.Result.GetProperty("steps").EnumerateArray().Any((JsonElement s) => s.GetProperty("name").GetString() == "work" && s.TryGetProperty("hit", out var value2) && value2.ValueKind == JsonValueKind.True))
			{
				return false;
			}
			Directory.CreateDirectory(text);
			string text2 = Path.Combine(text, "core.rpf");
			MgCoreResult result2 = core.RunAsync("place.build", new Dictionary<string, object>
			{
				["root"] = root,
				["place"] = place,
				["steps"] = value,
				["out"] = text2,
				["overwrite"] = true
			}, null, cancellationTokenSource.Token).GetAwaiter().GetResult();
			worldShadowRecord.CoreMs = stopwatch.ElapsedMilliseconds;
			if (!result2.Ok)
			{
				Refused(worldShadowRecord, result2, "place.build");
				worldShadowRecord.Detail += "; путь C#";
				Write(worldShadowRecord);
				CorePrimary.Log("place_build", worldShadowRecord);
				return false;
			}
			rpf = File.ReadAllBytes(text2);
			worldShadowRecord.Result = "primary";
			worldShadowRecord.Core = $"{rpf.Length} Б, sha {Convert.ToHexString(SHA256.HashData(rpf)).ToLowerInvariant().Substring(0, 12)}";
			Write(worldShadowRecord);
			CorePrimary.Log("place_build", worldShadowRecord);
			return true;
		}
		catch (Exception ex)
		{
			rpf = null;
			worldShadowRecord.Result = "error";
			worldShadowRecord.Key = "place.primary_exception";
			worldShadowRecord.Detail = ex.GetType().Name + ": " + ex.Message + "; путь C#";
			Write(worldShadowRecord);
			CorePrimary.Log("place_build", worldShadowRecord);
			return false;
		}
		finally
		{
			TryDelete(text);
		}
	}

	public static bool HasRootEntry(byte[] rpf, string name)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(new MemoryStream(rpf, writable: false), "place.rpf");
			return rageArchiveWrapper.Root.GetFiles().Any((IArchiveFile f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
		}
		catch
		{
			return false;
		}
	}

	private static async Task Compare(Ticket t, WorldShadowRecord rec, string mgSha, long mgLen)
	{
		MgCoreLoadResult mgCoreLoadResult = _load();
		MgCore core = mgCoreLoadResult.Core;
		if (core == null)
		{
			rec.Result = "core_unavailable";
			rec.Key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
			rec.Detail = mgCoreLoadResult.Message;
			lock (Gate)
			{
				if (_tripped == null)
				{
					_tripped = rec.Key;
				}
				return;
			}
		}
		rec.CoreVersion = CoreReduxDll.BuildOf(core);
		await Slots.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			using CancellationTokenSource cts = new CancellationTokenSource(Timeout);
			string root = Root;
			Directory.CreateDirectory(root);
			object[] steps = Steps(t.CoreDir, t.Recipe);
			Stopwatch sw = Stopwatch.StartNew();
			MgCoreResult mgCoreResult = await core.RunAsync("place.plan", new Dictionary<string, object>
			{
				["root"] = root,
				["place"] = t.Place,
				["steps"] = steps
			}, null, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
			long planMs = sw.ElapsedMilliseconds;
			if (!mgCoreResult.Ok)
			{
				Refused(rec, mgCoreResult, "place.plan");
				return;
			}
			string text = null;
			bool workHit = false;
			foreach (JsonElement item in mgCoreResult.Result.GetProperty("steps").EnumerateArray())
			{
				if (item.GetProperty("name").GetString() == "work")
				{
					text = item.GetProperty("key").GetString();
					workHit = item.TryGetProperty("hit", out var value) && value.ValueKind == JsonValueKind.True;
				}
			}
			if (text == null)
			{
				rec.Result = "error";
				rec.Key = "place.no_work_key";
				return;
			}
			sw.Restart();
			if (!workHit)
			{
				MgCoreResult mgCoreResult2 = await core.RunAsync("place.step_put", new Dictionary<string, object>
				{
					["root"] = root,
					["place"] = t.Place,
					["step"] = "work",
					["key"] = text,
					["src"] = t.Snap
				}, null, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
				if (!mgCoreResult2.Ok)
				{
					Refused(rec, mgCoreResult2, "place.step_put");
					return;
				}
			}
			long putMs = sw.ElapsedMilliseconds;
			sw.Restart();
			string outRpf = Path.Combine(t.Dir, "core.rpf");
			MgCoreResult mgCoreResult3 = await core.RunAsync("place.build", new Dictionary<string, object>
			{
				["root"] = root,
				["place"] = t.Place,
				["steps"] = steps,
				["out"] = outRpf,
				["overwrite"] = true
			}, null, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
			long elapsedMilliseconds = sw.ElapsedMilliseconds;
			rec.CoreMs = planMs + putMs + elapsedMilliseconds;
			if (!mgCoreResult3.Ok)
			{
				Refused(rec, mgCoreResult3, "place.build");
				return;
			}
			string text2 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(outRpf))).ToLowerInvariant();
			long length = new FileInfo(outRpf).Length;
			rec.Mg = $"{mgLen} Б, sha {mgSha.Substring(0, 12)}";
			rec.Core = $"{length} Б, sha {text2.Substring(0, 12)}; work {(workHit ? "из кэша" : "положен")}; plan {planMs} мс, put {putMs} мс, build {elapsedMilliseconds} мс";
			if (mgSha == text2)
			{
				rec.Result = "equal";
				return;
			}
			rec.Result = "diff";
			rec.Detail = $"архив: C# {mgLen} Б, ядро {length} Б";
		}
		catch (OperationCanceledException)
		{
			rec.Result = "timeout";
			rec.Key = "place.timeout";
		}
		finally
		{
			Slots.Release();
		}
	}

	private static void Refused(WorldShadowRecord rec, MgCoreResult r, string op)
	{
		rec.Result = "core_refused";
		rec.Key = r.Error?.Key ?? $"core.code_{r.Code}";
		rec.Detail = op + ": " + r.Error?.Message;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool CreateHardLinkW(string newFile, string existing, nint security);

	private static void TryDelete(string dir)
	{
		try
		{
			if (Directory.Exists(dir))
			{
				Directory.Delete(dir, recursive: true);
			}
		}
		catch
		{
		}
	}

	private static void Write(WorldShadowRecord rec)
	{
		try
		{
			CoreShadowJournal.World.Write(rec.ToLogLine(), rec.ToJson());
		}
		catch
		{
		}
	}

	public static Task DrainAsync()
	{
		Task[] tasks;
		lock (Gate)
		{
			tasks = Running.ToArray();
		}
		return Task.WhenAll(tasks);
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null)
	{
		lock (Gate)
		{
			_tripped = null;
		}
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
	}
}
