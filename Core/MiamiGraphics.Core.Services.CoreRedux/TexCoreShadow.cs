using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.GunSounds;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class TexCoreShadow
{
	internal sealed record Out(string Text, byte[]? Bytes, string? Like = null)
	{
		public override string ToString()
		{
			return Text + ((Bytes == null) ? "" : (" sha=" + Sha(Bytes).Substring(0, 16)));
		}
	}

	internal static class ResourceTextures
	{
		public static string? Diff(string fileName, byte[] a, byte[] b)
		{
			List<string> list = Read(fileName, a);
			List<string> list2 = Read(fileName, b);
			if (list.Count != list2.Count)
			{
				return $"текстур MG {list.Count}, ядро {list2.Count}";
			}
			foreach (var (text, text2) in list.Zip(list2))
			{
				if (text != text2)
				{
					return "MG " + text + " / ядро " + text2;
				}
			}
			return null;
		}

		public static string? PixelDiff(string fileName, byte[] a, byte[] b)
		{
			List<string> list = Read(fileName, a, pixels: true);
			List<string> second = Read(fileName, b, pixels: true);
			List<string> list2 = (from p in list.Zip(second)
				where p.First != p.Second
				select p.First.Split('|')[0]).ToList();
			if (list2.Count != 0)
			{
				return $"{list2.Count} из {list.Count} ({string.Join(", ", list2.Take(4))}{((list2.Count > 4) ? ", …" : "")})";
			}
			return null;
		}

		public static List<string> Read(string fileName, byte[] bytes, bool pixels = false)
		{
			List<TextureDictionary> list = new List<TextureDictionary>();
			if (fileName.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(bytes);
				list.Add(ydrFile.Drawable?.ShaderGroup?.TextureDictionary);
			}
			else if (fileName.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase))
			{
				YddFile yddFile = new YddFile();
				yddFile.Load(bytes);
				Drawable[] array = yddFile.DrawableDict?.Drawables?.data_items ?? Array.Empty<Drawable>();
				for (int i = 0; i < array.Length; i++)
				{
					list.Add(array[i]?.ShaderGroup?.TextureDictionary);
				}
			}
			else
			{
				YtdFile ytdFile = new YtdFile();
				ytdFile.Load(bytes);
				list.Add(ytdFile.TextureDict);
			}
			List<string> list2 = (from t in list.SelectMany((TextureDictionary d) => d?.Textures?.data_items ?? Array.Empty<Texture>())
				where t != null
				select $"{t.Name}|{t.Width}x{t.Height}|{t.Format}|{t.Levels}" + (pixels ? ("|" + Sha(t.Data?.FullData ?? Array.Empty<byte>()).Substring(0, 16)) : "")).ToList();
			list2.Sort(StringComparer.Ordinal);
			return list2;
		}
	}

	internal const long MaxInput = 268435456L;

	internal const int MaxPending = 8;

	private static readonly SemaphoreSlim Slots = new SemaphoreSlim(1);

	private static readonly object Gate = new object();

	private static string? _tripped;

	private static readonly List<Task> Running = new List<Task>();

	private static int _pending;

	private static string? _rootOverride;

	private static string? _keysOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(120.0);

	internal static TimeSpan GameTimeout { get; set; } = TimeSpan.FromMinutes(10.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_tex_shadow");

	public static string? TrippedBy
	{
		get
		{
			lock (Gate)
			{
				return _tripped;
			}
		}
	}

	private static bool Off
	{
		get
		{
			if (TexCoreShadowSwitch.DisabledReason() == null)
			{
				return TrippedBy != null;
			}
			return true;
		}
	}

	public static void Overlay(byte[]? baseYtd, byte[]? overlayYtd, IReadOnlyList<string> names, GraphicsYtdMerger.MergeResult mg, long mgMs)
	{
		try
		{
			if (Off || baseYtd == null || baseYtd.Length <= 0 || overlayYtd == null || overlayYtd.Length <= 0 || baseYtd.LongLength + overlayYtd.LongLength > 268435456)
			{
				return;
			}
			string[] list = names.ToArray();
			baseYtd = baseYtd.ToArray();
			overlayYtd = overlayYtd.ToArray();
			string mgError = (mg.Success ? null : mg.Error);
			Out mg2 = (mg.Success ? new Out(Lists(mg.Applied, mg.Missing), mg.Bytes) : null);
			Launch("ytd.overlay", "graphics.ytd", mgMs, mg2, mgError, Timeout, (string dir) =>
			{
				string b = Put(dir, "base.ytd", baseYtd);
				string o = Put(dir, "overlay.ytd", overlayYtd);
				string outFile = Path.Combine(dir, "out.ytd");
				return (MgCore core) => core.RunAsync("ytd.overlay", new Dictionary<string, object>
				{
					["ytd"] = b,
					["out"] = outFile,
					["overlay"] = o,
					["names"] = list
				});
			}, (JsonElement r, string dir) =>
			{
				List<string?> applied = (from x in r.GetProperty("applied").EnumerateArray()
					select x.GetString() ?? "").ToList();
				List<string> missing = (from x in r.GetProperty("missing").EnumerateArray()
					select x.GetString() ?? "").ToList();
				return new Out(Lists(applied, missing), File.ReadAllBytes(Path.Combine(dir, "out.ytd")));
			}, CompareYtd);
		}
		catch
		{
		}
	}

	private static string Lists(IEnumerable<string> applied, IEnumerable<string> missing)
	{
		return "applied=" + string.Join(",", applied.Select((string x) => x.ToLowerInvariant())) + " missing=" + string.Join(",", missing.Select((string x) => x.ToLowerInvariant()));
	}

	public static void Rename(byte[]? ytd, string? oldName, string? newName, YtdRenameResult mg, long mgMs)
	{
		try
		{
			if (Off || ytd == null || ytd.Length <= 0 || ytd.LongLength > 268435456 || string.IsNullOrEmpty(oldName) || string.IsNullOrEmpty(newName))
			{
				return;
			}
			ytd = ytd.ToArray();
			string mgError = (mg.Success ? null : mg.ErrorMessage);
			Out mg2;
			if (mg.Success)
			{
				mg2 = (mg.WasNoOp ? new Out("no_op", null) : new Out("renamed", mg.OutputBytes));
			}
			else
			{
				mg2 = null;
			}
			Launch("ytd.rename", oldName + " -> " + newName, mgMs, mg2, mgError, Timeout, (string dir) =>
			{
				string y = Put(dir, "in.ytd", ytd);
				string outFile = Path.Combine(dir, "out.ytd");
				return (MgCore core) => core.RunAsync("ytd.rename", new Dictionary<string, object>
				{
					["ytd"] = y,
					["out"] = outFile,
					["old"] = oldName,
					["new"] = newName
				});
			}, (JsonElement r, string dir) => (!r.TryGetProperty("no_op", out var value) || value.ValueKind != JsonValueKind.True) ? new Out("renamed", File.ReadAllBytes(Path.Combine(dir, "out.ytd"))) : new Out("no_op", null), CompareYtd);
		}
		catch
		{
		}
	}

	public static bool TryShrinkCore(string fileName, byte[] bytes, long target, bool batch, out OversizedResourceShrinker.Outcome? outcome)
	{
		outcome = null;
		string text;
		long num;
		try
		{
			if (bytes == null || !OversizedResourceShrinker.IsShrinkable(fileName))
			{
				return false;
			}
			text = (fileName.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) ? "res_shrink" : "res_shrink_models");
			if (!CorePrimary.On(text))
			{
				return false;
			}
			num = OversizedResourceShrinker.PayloadSizeFromHeader(bytes);
			if (num < 0 || num <= target)
			{
				return false;
			}
		}
		catch
		{
			return false;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		string text2 = "error";
		string text3 = "tex.exception";
		string text4 = null;
		string text5 = Path.Combine(Root, "primary_" + Guid.NewGuid().ToString("N").Substring(0, 12));
		try
		{
			if (bytes.LongLength > 268435456)
			{
				text2 = "refused";
				text3 = "tex.too_big";
				return false;
			}
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				text2 = "unavailable";
				text3 = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				return false;
			}
			Directory.CreateDirectory(text5);
			string f = Put(text5, "in.bin", bytes);
			string outFile = Path.Combine(text5, "out.bin");
			Task<MgCoreResult> task = Task.Run(() => core.RunAsync("res.shrink", new Dictionary<string, object>
			{
				["file"] = f,
				["out"] = outFile,
				["name"] = fileName,
				["target"] = target,
				["batch"] = batch,
				["rules"] = "csharp"
			}));
			if (!task.Wait(Timeout))
			{
				text2 = "refused";
				text3 = "tex.timeout";
				string left = text5;
				task.ContinueWith((Task<MgCoreResult> _) =>
				{
					try
					{
						Directory.Delete(left, recursive: true);
					}
					catch
					{
					}
				}, TaskScheduler.Default);
				text5 = "";
				return false;
			}
			MgCoreResult result = task.Result;
			if (!result.Ok)
			{
				text2 = "refused";
				text3 = result.Error?.Key ?? $"core.code_{result.Code}";
				return false;
			}
			JsonElement result2 = result.Result;
			text4 = LikeCsharp(result2);
			if (result2.TryGetProperty("unsupported", out var value) && value.ValueKind == JsonValueKind.True)
			{
				text2 = "refused";
				text3 = "shrink.unsupported";
				return false;
			}
			if ((!(text4 == "pixels") && !(text4 == "bytes")) || 1 == 0)
			{
				text2 = "refused";
				text3 = "shrink.not_like_csharp";
				return false;
			}
			bool flag = result2.TryGetProperty("changed", out var value2) && value2.ValueKind == JsonValueKind.True;
			byte[] bytes2 = bytes;
			if (flag)
			{
				if (!File.Exists(outFile))
				{
					text2 = "refused";
					text3 = "shrink.no_out";
					return false;
				}
				bytes2 = File.ReadAllBytes(outFile);
			}
			long afterBytes = ((result2.TryGetProperty("after", out var value3) && value3.ValueKind == JsonValueKind.Number) ? value3.GetInt64() : OversizedResourceShrinker.PayloadSizeFromHeader(bytes2));
			if (result2.TryGetProperty("before", out var value4) && value4.ValueKind == JsonValueKind.Number)
			{
				num = value4.GetInt64();
			}
			List<string> list = new List<string>();
			if (result2.TryGetProperty("steps", out var value5) && value5.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item in value5.EnumerateArray())
				{
					list.Add((item.ValueKind == JsonValueKind.String) ? item.GetString() : item.GetRawText());
				}
			}
			outcome = new OversizedResourceShrinker.Outcome(bytes2, flag, num, afterBytes, list);
			text2 = "core";
			text3 = null;
			return true;
		}
		catch (Exception)
		{
			text2 = "error";
			text3 = "tex.exception";
			return false;
		}
		finally
		{
			try
			{
				if (text5.Length > 0 && Directory.Exists(text5))
				{
					Directory.Delete(text5, recursive: true);
				}
			}
			catch
			{
			}
			CorePrimary.Log(text, "res.shrink", text2, (text2 == "core") ? null : text3, stopwatch.ElapsedMilliseconds, text4);
		}
	}

	public static byte[]? ShrinkInput(string fileName, byte[] bytes, long target)
	{
		try
		{
			if (Off || bytes == null || bytes.LongLength > 268435456)
			{
				return null;
			}
			if (!OversizedResourceShrinker.IsShrinkable(fileName))
			{
				return null;
			}
			if (OversizedResourceShrinker.PayloadSizeFromHeader(bytes) <= target)
			{
				return null;
			}
			return bytes.ToArray();
		}
		catch
		{
			return null;
		}
	}

	public static void Shrink(string fileName, byte[] input, long target, bool batch, OversizedResourceShrinker.Outcome mg, long mgMs)
	{
		try
		{
			if (Off)
			{
				return;
			}
			Out mg2 = new Out(ShrinkDecision(mg.Changed, mg.AfterBytes, target), mg.Changed ? mg.Bytes : null);
			Launch("res.shrink", fileName, mgMs, mg2, null, Timeout, (string dir) =>
			{
				string f = Put(dir, "in.bin", input);
				string outFile = Path.Combine(dir, "out.bin");
				return (MgCore core) => core.RunAsync("res.shrink", new Dictionary<string, object>
				{
					["file"] = f,
					["out"] = outFile,
					["name"] = fileName,
					["target"] = target,
					["batch"] = batch
				});
			}, (JsonElement r, string dir) =>
			{
				bool boolean = r.GetProperty("changed").GetBoolean();
				long after = ((r.TryGetProperty("after", out var value) && value.ValueKind == JsonValueKind.Number) ? value.GetInt64() : (-1));
				string path = Path.Combine(dir, "out.bin");
				return new Out(ShrinkDecision(boolean, after, target), (boolean && File.Exists(path)) ? File.ReadAllBytes(path) : null, LikeCsharp(r));
			}, (Out m, Out c) => CompareShrunk(fileName, m, c));
		}
		catch
		{
		}
	}

	internal static (string? Diff, string? Note) CompareShrunk(string fileName, Out m, Out c)
	{
		if (m.Text != c.Text)
		{
			return (Diff: "MG " + m.Text + " / ядро " + c.Text, Note: null);
		}
		if (m.Bytes == null || c.Bytes == null)
		{
			return (Diff: null, Note: null);
		}
		if (m.Bytes.AsSpan().SequenceEqual(c.Bytes))
		{
			return (Diff: null, Note: "bytes");
		}
		string text = ResourceTextures.Diff(fileName, m.Bytes, c.Bytes);
		if (text != null)
		{
			return (Diff: "текстуры: " + text, Note: null);
		}
		string text2 = ResourceTextures.PixelDiff(fileName, m.Bytes, c.Bytes);
		return (Diff: (text2 == null) ? null : ("пиксели: " + text2), Note: "pixels");
	}

	internal static string? LikeCsharp(JsonElement r)
	{
		if (!r.TryGetProperty("like_csharp", out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}

	private static string ShrinkDecision(bool changed, long after, long target)
	{
		if (!changed)
		{
			return "unchanged";
		}
		if (after < 0 || after > target)
		{
			return "shrunk_over_target";
		}
		return "shrunk_under_target";
	}

	public static void NoDirtMajestic(byte[]? logosPack, VehicleDirtService.Built? mg, Exception? mgError, long mgMs)
	{
		try
		{
			if (Off || logosPack == null || logosPack.Length <= 0 || logosPack.LongLength > 268435456)
			{
				return;
			}
			logosPack = logosPack.ToArray();
			string keys = KeysDir();
			Launch("veh.nodirt", "majestic", mgMs, ((object)mg == null) ? null : NoDirtOut(mg.Rpf, "majestic_vehshare.ytd", mg.Cleared), (mgError == null) ? null : (mgError.GetType().Name + ": " + mgError.Message), Timeout, (string dir) =>
			{
				string p = Put(dir, "miami_cars.rpf", logosPack);
				string outFile = Path.Combine(dir, "out.rpf");
				return (MgCore core) => core.RunAsync("veh.nodirt", new Dictionary<string, object>
				{
					["source"] = "majestic",
					["pack"] = p,
					["out"] = outFile,
					["keys"] = keys
				});
			}, (JsonElement r, string dir) => NoDirtOut(File.ReadAllBytes(Path.Combine(dir, "out.rpf")), "majestic_vehshare.ytd", Cleared(r)), CompareYtd);
		}
		catch
		{
		}
	}

	public static void NoDirtGame(string gtaRoot, VehicleDirtService.Built? mg, Exception? mgError, long mgMs)
	{
		try
		{
			if (Off || string.IsNullOrEmpty(gtaRoot) || !Directory.Exists(gtaRoot))
			{
				return;
			}
			string keys = KeysDir();
			if (keys == null)
			{
				return;
			}
			string cache = Path.Combine(Root, "index");
			Launch("veh.nodirt", "game", mgMs, ((object)mg == null) ? null : NoDirtOut(mg.Rpf, "vehshare.ytd", mg.Cleared), (mgError == null) ? null : (mgError.GetType().Name + ": " + mgError.Message), GameTimeout, (string dir) =>
			{
				Directory.CreateDirectory(cache);
				string outFile = Path.Combine(dir, "out.rpf");
				return (MgCore core) => core.RunAsync("veh.nodirt", new Dictionary<string, object>
				{
					["source"] = "game",
					["game"] = gtaRoot,
					["cache"] = cache,
					["keys"] = keys,
					["out"] = outFile
				});
			}, (JsonElement r, string dir) => NoDirtOut(File.ReadAllBytes(Path.Combine(dir, "out.rpf")), "vehshare.ytd", Cleared(r)), CompareYtd);
		}
		catch
		{
		}
	}

	private static int Cleared(JsonElement r)
	{
		if (!r.TryGetProperty("cleared", out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return -1;
		}
		return value.GetInt32();
	}

	private static Out NoDirtOut(byte[] rpf, string txd, int cleared)
	{
		byte[] bytes = null;
		List<string> list = new List<string>();
		using (MemoryStream stream = new MemoryStream(rpf, writable: false))
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, "nodirt.rpf", leaveOpen: true);
			IArchiveFile[] files = rageArchiveWrapper.Root.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				list.Add(archiveFile.Name.ToLowerInvariant());
				if (string.Equals(archiveFile.Name, txd, StringComparison.OrdinalIgnoreCase))
				{
					bytes = PatchCustomizationSupport.GetRealFileBytes(archiveFile);
				}
			}
		}
		list.Sort(StringComparer.Ordinal);
		return new Out($"files={string.Join(",", list)} cleared={cleared}", bytes);
	}

	private static (string? Diff, string? Note) CompareYtd(Out m, Out c)
	{
		if (m.Text != c.Text)
		{
			return (Diff: "MG " + m.Text + " / ядро " + c.Text, Note: null);
		}
		if (m.Bytes == null && c.Bytes == null)
		{
			return (Diff: null, Note: null);
		}
		if (m.Bytes == null || c.Bytes == null)
		{
			return (Diff: "байты: MG " + ((m.Bytes == null) ? "нет" : "есть") + ", ядро " + ((c.Bytes == null) ? "нет" : "есть"), Note: null);
		}
		if (m.Bytes.AsSpan().SequenceEqual(c.Bytes))
		{
			return (Diff: null, Note: "bytes");
		}
		string text = TweaksCoreShadow.YtdStructure.Diff(m.Bytes, c.Bytes);
		return (Diff: (text == null) ? null : ("словарь текстур: " + text), Note: "ytd_structure");
	}

	private static void Launch(string op, string name, long mgMs, Out? mg, string? mgError, TimeSpan timeout, Func<string, Func<MgCore, Task<MgCoreResult>>> prepare, Func<JsonElement, string, Out> coreOut, Func<Out, Out, (string? Diff, string? Note)> compare)
	{
		if (Interlocked.Increment(ref _pending) > 8)
		{
			Interlocked.Decrement(ref _pending);
			Write(new TexShadowRecord
			{
				Op = op,
				Name = name,
				Result = "skipped_busy",
				MgMs = mgMs
			});
			return;
		}
		Task task = Task.Run(async () =>
		{
			TexShadowRecord rec = new TexShadowRecord
			{
				Op = op,
				Name = name,
				MgMs = mgMs,
				Mg = mg?.ToString(),
				MgError = mgError
			};
			string dir = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
			try
			{
				MgCoreLoadResult mgCoreLoadResult = _load();
				MgCore core = mgCoreLoadResult.Core;
				if (core == null)
				{
					rec.Result = "core_unavailable";
					rec.Key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
					rec.Detail = mgCoreLoadResult.Message;
					Trip(rec.Key, mgCoreLoadResult.Message);
				}
				else
				{
					rec.CoreVersion = CoreReduxDll.BuildOf(core);
					await Slots.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
					MgCoreResult mgCoreResult;
					try
					{
						Directory.CreateDirectory(dir);
						Func<MgCore, Task<MgCoreResult>> func = prepare(dir);
						Stopwatch sw = Stopwatch.StartNew();
						Task<MgCoreResult> run = func(core);
						if (await Task.WhenAny(run, Task.Delay(timeout)).ConfigureAwait(continueOnCapturedContext: false) != run)
						{
							rec.CoreMs = sw.ElapsedMilliseconds;
							rec.Result = "timeout";
							rec.Key = "tex.timeout";
							run.ContinueWith((Task<MgCoreResult> _) =>
							{
								try
								{
									Directory.Delete(dir, recursive: true);
								}
								catch
								{
								}
							}, TaskScheduler.Default);
							dir = "";
							return;
						}
						mgCoreResult = await run.ConfigureAwait(continueOnCapturedContext: false);
						rec.CoreMs = sw.ElapsedMilliseconds;
					}
					finally
					{
						Slots.Release();
					}
					if (!mgCoreResult.Ok)
					{
						rec.Key = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
						rec.Detail = mgCoreResult.Error?.Message;
						rec.Result = ((mgError != null) ? "both_refused" : "core_refused");
					}
					else
					{
						Out obj = coreOut(mgCoreResult.Result, dir);
						rec.Core = obj.ToString();
						rec.LikeCsharp = obj.Like;
						if (mgError != null || (object)mg == null)
						{
							rec.Result = "mg_failed";
						}
						else
						{
							(string, string) tuple = compare(mg, obj);
							string item = tuple.Item1;
							string item2 = tuple.Item2;
							rec.Note = item2;
							rec.Result = ((item == null) ? "equal" : "diff");
							rec.Detail = item;
						}
					}
				}
			}
			catch (Exception ex)
			{
				rec.Result = "error";
				rec.Key = "tex.exception";
				rec.Detail = ex.GetType().Name + ": " + ex.Message;
			}
			finally
			{
				Interlocked.Decrement(ref _pending);
				try
				{
					if (dir.Length > 0 && Directory.Exists(dir))
					{
						Directory.Delete(dir, recursive: true);
					}
				}
				catch
				{
				}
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

	private static string Put(string dir, string name, byte[] bytes)
	{
		string text = Path.Combine(dir, name);
		File.WriteAllBytes(text, bytes);
		return text;
	}

	private static string? KeysDir()
	{
		if (_keysOverride != null)
		{
			return _keysOverride;
		}
		try
		{
			return GunSoundKeys.FindKeysDir();
		}
		catch
		{
			return null;
		}
	}

	internal static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}

	public static Task DrainAsync()
	{
		lock (Gate)
		{
			return Task.WhenAll(Running.ToArray());
		}
	}

	private static void Trip(string key, string? detail)
	{
		bool flag;
		lock (Gate)
		{
			flag = _tripped == null;
			if (flag)
			{
				_tripped = key;
			}
		}
		if (flag)
		{
			try
			{
				Console.WriteLine("[MgCore] tex: тень словарей текстур выключена до конца запуска: " + key + (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")")));
			}
			catch
			{
			}
		}
	}

	private static void Write(TexShadowRecord rec)
	{
		CoreShadowJournal.Tex.Write(rec.ToLogLine(), rec.ToJson());
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null, string? keys = null)
	{
		lock (Gate)
		{
			_tripped = null;
		}
		Interlocked.Exchange(ref _pending, 0);
		_rootOverride = root;
		_keysOverride = keys;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromSeconds(120.0);
		GameTimeout = TimeSpan.FromMinutes(10.0);
	}
}
