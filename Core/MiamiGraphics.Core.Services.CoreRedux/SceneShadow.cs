using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class SceneShadow
{
	private static readonly SemaphoreSlim Slots = new SemaphoreSlim(1);

	private static readonly object Gate = new object();

	private static readonly List<Task> Running = new List<Task>();

	private static readonly HashSet<string> SeenGet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static bool _gcDone;

	private static string? _tripped;

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5.0);

	internal static string Root => _rootOverride ?? AppDataRoot.Dir("scene-shadow");

	public static bool Off
	{
		get
		{
			if (SceneShadowSwitch.DisabledReason() == null || CorePrimary.On("scene_cache"))
			{
				return _tripped != null;
			}
			return true;
		}
	}

	public static bool TryRestore(string set, string place, string key, string dir)
	{
		if (!CorePrimary.On("scene_cache") || _tripped != null)
		{
			return false;
		}
		WorldShadowRecord worldShadowRecord = new WorldShadowRecord
		{
			Op = "scene.get",
			Name = $"{set}/{place}/{key}",
			Note = "основной путь ядра"
		};
		string text = dir.TrimEnd('\\', '/') + ".core-" + Guid.NewGuid().ToString("N").Substring(0, 8);
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			if (!Directory.Exists(Root))
			{
				return false;
			}
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				worldShadowRecord.Result = "core_unavailable";
				worldShadowRecord.Key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				Write(worldShadowRecord);
				CorePrimary.Log("scene_cache", worldShadowRecord);
				return false;
			}
			worldShadowRecord.CoreVersion = CoreReduxDll.BuildOf(core);
			using CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(Timeout);
			MgCoreResult result = core.RunAsync("scene.materialize", new Dictionary<string, object>
			{
				["root"] = Root,
				["set"] = set,
				["place"] = place,
				["key"] = key,
				["out"] = text,
				["mode"] = "copy"
			}, null, cancellationTokenSource.Token).GetAwaiter().GetResult();
			worldShadowRecord.CoreMs = stopwatch.ElapsedMilliseconds;
			if (!result.Ok)
			{
				string text2 = result.Error?.Key;
				if ((text2 == "place.scene_missing" || text2 == "place.object_missing") ? true : false)
				{
					return false;
				}
				Refused(worldShadowRecord, result);
				worldShadowRecord.Detail += "; путь C#";
				Write(worldShadowRecord);
				CorePrimary.Log("scene_cache", worldShadowRecord);
				return false;
			}
			if (!File.Exists(Path.Combine(text, "scene.json")) || !File.Exists(Path.Combine(text, "climbs.json")))
			{
				worldShadowRecord.Result = "error";
				worldShadowRecord.Key = "scene.primary_incomplete";
				worldShadowRecord.Detail = "у сцены ядра нет scene.json или climbs.json; путь C#";
				Write(worldShadowRecord);
				CorePrimary.Log("scene_cache", worldShadowRecord);
				return false;
			}
			if (Directory.Exists(dir))
			{
				Directory.Delete(dir, recursive: true);
			}
			Directory.Move(text, dir);
			int value = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Count();
			worldShadowRecord.Result = "primary";
			worldShadowRecord.Core = $"файлов {value}, materialize {worldShadowRecord.CoreMs} мс";
			Write(worldShadowRecord);
			CorePrimary.Log("scene_cache", worldShadowRecord);
			return true;
		}
		catch (Exception ex)
		{
			worldShadowRecord.Result = "error";
			worldShadowRecord.Key = "scene.primary_exception";
			worldShadowRecord.Detail = ex.GetType().Name + ": " + ex.Message + "; путь C#";
			Write(worldShadowRecord);
			CorePrimary.Log("scene_cache", worldShadowRecord);
			return false;
		}
		finally
		{
			try
			{
				if (Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	public static void Put(string set, string place, string key, string dir, long mgMs)
	{
		try
		{
			if (Off)
			{
				return;
			}
			Launch("scene.put", $"{set}/{place}/{key}", mgMs, async (MgCore core, WorldShadowRecord rec, CancellationToken ct) =>
			{
				string root = Root;
				Stopwatch sw = Stopwatch.StartNew();
				MgCoreResult put = await core.RunAsync("scene.put", new Dictionary<string, object>
				{
					["root"] = root,
					["set"] = set,
					["place"] = place,
					["key"] = key,
					["src"] = dir,
					["keep_others"] = true
				}, null, ct).ConfigureAwait(continueOnCapturedContext: false);
				long putMs = sw.ElapsedMilliseconds;
				if (!put.Ok)
				{
					Refused(rec, put);
					return;
				}
				string tmp = Path.Combine(Path.GetTempPath(), "mg_scene_shadow", Guid.NewGuid().ToString("N").Substring(0, 12));
				try
				{
					sw.Restart();
					MgCoreResult mgCoreResult = await core.RunAsync("scene.materialize", new Dictionary<string, object>
					{
						["root"] = root,
						["set"] = set,
						["place"] = place,
						["key"] = key,
						["out"] = tmp,
						["mode"] = "copy"
					}, null, ct).ConfigureAwait(continueOnCapturedContext: false);
					long elapsedMilliseconds = sw.ElapsedMilliseconds;
					rec.CoreMs = putMs + elapsedMilliseconds;
					if (!mgCoreResult.Ok)
					{
						Refused(rec, mgCoreResult);
					}
					else
					{
						List<string> list = CompareDirs(dir, tmp, out var files, out var bytes);
						rec.Mg = $"файлов {files}, {bytes} Б";
						rec.Core = $"новых байт {Num(put.Result, "new_bytes")}, put {putMs} мс, materialize {elapsedMilliseconds} мс";
						rec.Result = ((list.Count == 0) ? "equal" : "diff");
						if (list.Count > 0)
						{
							rec.Detail = $"расхождений {list.Count}: " + string.Join("; ", list.Take(5));
						}
					}
				}
				finally
				{
					try
					{
						if (Directory.Exists(tmp))
						{
							Directory.Delete(tmp, recursive: true);
						}
					}
					catch
					{
					}
				}
			});
		}
		catch
		{
		}
	}

	public static void Get(string set, string place, string key, bool mgFound)
	{
		try
		{
			if (Off)
			{
				return;
			}
			lock (Gate)
			{
				if (!SeenGet.Add($"{set}/{place}/{key}"))
				{
					return;
				}
			}
			Launch("scene.get", $"{set}/{place}/{key}", 0L, async (MgCore core, WorldShadowRecord rec, CancellationToken ct) =>
			{
				MgCoreResult mgCoreResult = await core.RunAsync("scene.get", new Dictionary<string, object>
				{
					["root"] = Root,
					["set"] = set,
					["place"] = place,
					["key"] = key
				}, null, ct).ConfigureAwait(continueOnCapturedContext: false);
				bool flag = !mgCoreResult.Ok;
				if (flag)
				{
					string text = mgCoreResult.Error?.Key;
					bool flag2 = ((text == "place.scene_missing" || text == "place.object_missing") ? true : false);
					flag = flag2;
				}
				bool flag3 = flag;
				if (!mgCoreResult.Ok && !flag3)
				{
					Refused(rec, mgCoreResult);
				}
				else
				{
					bool ok = mgCoreResult.Ok;
					rec.Mg = (mgFound ? "есть" : "нет");
					rec.Core = (ok ? $"есть, файлов {((mgCoreResult.Result.TryGetProperty("files", out var value) && value.ValueKind == JsonValueKind.Array) ? value.GetArrayLength() : (-1))}" : mgCoreResult.Error?.Key);
					WorldShadowRecord worldShadowRecord = rec;
					string result = ((mgFound == ok) ? "equal" : (mgFound ? "diff" : "equal"));
					worldShadowRecord.Result = result;
					if (mgFound && !ok)
					{
						rec.Key = "scene.miss";
					}
					if (!mgFound & ok)
					{
						rec.Note = "у ядра сцена есть, C# выгрузит заново";
					}
				}
			});
		}
		catch
		{
		}
	}

	private static void Launch(string op, string name, long mgMs, Func<MgCore, WorldShadowRecord, CancellationToken, Task> body)
	{
		Task task = Task.Run(async () =>
		{
			WorldShadowRecord rec = new WorldShadowRecord
			{
				Op = op,
				Name = name,
				MgMs = mgMs
			};
			try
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
					bool flag;
					lock (Gate)
					{
						flag = !_gcDone;
						_gcDone = true;
					}
					if (flag)
					{
						Directory.CreateDirectory(Root);
						await core.RunAsync("scene.gc", new Dictionary<string, object> { ["root"] = Root }, null, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
					}
					await body(core, rec, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (OperationCanceledException)
				{
					rec.Result = "timeout";
					rec.Key = "scene.timeout";
				}
				finally
				{
					Slots.Release();
				}
			}
			catch (Exception ex2)
			{
				rec.Result = "error";
				rec.Key = "scene.exception";
				rec.Detail = ex2.GetType().Name + ": " + ex2.Message;
			}
			finally
			{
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

	internal static List<string> CompareDirs(string mine, string core, out int files, out long bytes)
	{
		List<string> list = new List<string>();
		Dictionary<string, string> a = List(mine);
		Dictionary<string, string> dictionary = List(core);
		files = a.Count;
		bytes = 0L;
		foreach (var (text3, text4) in a)
		{
			long length = new FileInfo(text4).Length;
			bytes += length;
			if (!dictionary.TryGetValue(text3, out var value))
			{
				list.Add("нет у ядра " + text3);
			}
			else if (new FileInfo(value).Length != length)
			{
				list.Add($"{text3}: {length}/{new FileInfo(value).Length} Б");
			}
			else if (!SHA256.HashData(File.ReadAllBytes(text4)).AsSpan().SequenceEqual(SHA256.HashData(File.ReadAllBytes(value))))
			{
				list.Add(text3 + ": байты");
			}
		}
		foreach (string item in dictionary.Keys.Where((string k) => !a.ContainsKey(k)))
		{
			list.Add("лишний у ядра " + item);
		}
		return list;
		static Dictionary<string, string> List(string d)
		{
			return Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).ToDictionary((string f) => Path.GetRelativePath(d, f).Replace('\\', '/'), (string f) => f, StringComparer.OrdinalIgnoreCase);
		}
	}

	private static long Num(JsonElement e, string k)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return -1L;
		}
		return value.GetInt64();
	}

	private static void Refused(WorldShadowRecord rec, MgCoreResult r)
	{
		rec.Result = "core_refused";
		rec.Key = r.Error?.Key ?? $"core.code_{r.Code}";
		rec.Detail = r.Error?.Message;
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
			_gcDone = false;
			SeenGet.Clear();
		}
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
	}
}
