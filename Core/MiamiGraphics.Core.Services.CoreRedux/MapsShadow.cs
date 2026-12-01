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
using MiamiGraphics.Core.Services.Flags;
using MiamiGraphics.Core.Services.GunSounds;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class MapsShadow
{
	private static readonly SemaphoreSlim Slots = new SemaphoreSlim(1);

	private static readonly object Gate = new object();

	private static readonly List<Task> Running = new List<Task>();

	private static readonly HashSet<string> Seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static string? _tripped;

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_maps_shadow");

	internal static string FlagsCache => Path.Combine(Root, "flags_cache");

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

	public static bool Off
	{
		get
		{
			if (MapsShadowSwitch.DisabledReason() == null)
			{
				return TrippedBy != null;
			}
			return true;
		}
	}

	public static void FlagsGame(string gtaRoot, FlagGame g, long mgMs)
	{
		try
		{
			if (Off || g == null || string.IsNullOrEmpty(gtaRoot))
			{
				return;
			}
			lock (Gate)
			{
				if (!Seen.Add("flags.game|" + g.Stamp))
				{
					return;
				}
			}
			List<(string Name, string Sha)> files = g.Files.Select((string f) => (Name: f.ToLowerInvariant(), Sha: (g.ShaOf(f) ?? "").ToLowerInvariant())).OrderBy(((string Name, string Sha) x) => x.Name, StringComparer.Ordinal).ToList();
			List<string> sheets = (from s in g.Kinds.Concat(g.Library)
				select $"{s.Id}|{s.Set}|{s.Sheet}|{s.Width}x{s.Height}|L{s.Levels}".ToLowerInvariant()).Distinct().OrderBy((string x) => x, StringComparer.Ordinal).ToList();
			List<string> modified = g.ModifiedFiles.Select((string f) => f.ToLowerInvariant()).OrderBy((string x) => x, StringComparer.Ordinal).ToList();
			string keys = KeysDir();
			RunAsync("world.flags.game", g.Stamp, mgMs, null, (string dir) => new Dictionary<string, object>
			{
				["game"] = gtaRoot,
				["keys"] = keys,
				["cache"] = FlagsCache
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				List<(string, string)> list2 = (from f in Arr(r, "files")
					select (Name: (Str(f, "name") ?? "").ToLowerInvariant(), Sha: (Str(f, "sha") ?? "").ToLowerInvariant())).OrderBy(((string Name, string Sha) x) => x.Name, StringComparer.Ordinal).ToList();
				List<string> list3 = (from s in Arr(r, "sheets")
					select $"{Str(s, "id")}|{Str(s, "set")}|{Str(s, "sheet")}|{Num(s, "w")}x{Num(s, "h")}|L{Num(s, "levels")}".ToLowerInvariant()).Distinct().OrderBy((string x) => x, StringComparer.Ordinal).ToList();
				IEnumerable<string> source;
				if (!r.TryGetProperty("modified", out var value) || value.ValueKind != JsonValueKind.Array)
				{
					IEnumerable<string> enumerable = Enumerable.Empty<string>();
					source = enumerable;
				}
				else
				{
					source = from x in value.EnumerateArray()
						select (x.GetString() ?? "").ToLowerInvariant();
				}
				List<string> list4 = source.OrderBy((string x) => x, StringComparer.Ordinal).ToList();
				rec.Mg = $"файлов {files.Count}, листов {sheets.Count}, правлено {modified.Count}" + (g.FromCache ? ", из кэша" : "");
				rec.Core = $"файлов {list2.Count}, листов {list3.Count}, правлено {list4.Count}" + ((r.TryGetProperty("cached", out var value2) && value2.ValueKind == JsonValueKind.True) ? ", из кэша" : "");
				string text = ListDiff("файлы", files.Select(((string Name, string Sha) f) => f.Name).ToList(), list2.Select(((string Name, string Sha) f) => f.Name).ToList());
				if (text != null)
				{
					list.Add(text);
				}
				else
				{
					for (int num = 0; num < files.Count; num++)
					{
						if (files[num].Sha.Length > 0 && list2[num].Item2.Length > 0 && !files[num].Sha.StartsWith(list2[num].Item2, StringComparison.Ordinal) && !list2[num].Item2.StartsWith(files[num].Sha, StringComparison.Ordinal))
						{
							list.Add($"{files[num].Name}: sha C# {Cut(files[num].Sha)}, ядро {Cut(list2[num].Item2)}");
						}
					}
				}
				string text2 = ListDiff("листы", sheets, list3);
				if (text2 != null)
				{
					list.Add(text2);
				}
				string text3 = ListDiff("правленые", modified, list4);
				if (text3 != null)
				{
					list.Add(text3);
				}
				return list;
			});
		}
		catch
		{
		}
	}

	public static void FlagsBuild(string gtaRoot, IReadOnlyList<FlagsBuilder.Item> items, FlagsBuilder.Result? mg, string? mgError, long mgMs)
	{
		try
		{
			if (Off || items == null || items.Count == 0 || string.IsNullOrEmpty(gtaRoot))
			{
				return;
			}
			List<(string Sheet, byte[] Rgba, string CopyFrom)> snap = items.Select((FlagsBuilder.Item i) => (Sheet: i.Sheet, Rgba: i.Rgba?.ToArray(), CopyFrom: i.CopyFrom)).ToList();
			string mgSha = (((object)mg == null) ? null : Sha(mg.Rpf));
			List<string> mgFiles = mg?.Files.Select((string f) => f.ToLowerInvariant()).OrderBy((string f) => f, StringComparer.Ordinal).ToList();
			string keys = KeysDir();
			RunAsync("world.flags.build", $"листов {items.Count}", mgMs, mgError, (string dir) =>
			{
				List<object> list = new List<object>();
				for (int i = 0; i < snap.Count; i++)
				{
					Dictionary<string, object> dictionary = new Dictionary<string, object> { ["sheet"] = snap[i].Sheet };
					byte[] item = snap[i].Rgba;
					if (item != null)
					{
						string text = Path.Combine(dir, $"sheet_{i}.rgba");
						File.WriteAllBytes(text, item);
						dictionary["rgba"] = text;
					}
					if (!string.IsNullOrWhiteSpace(snap[i].CopyFrom))
					{
						dictionary["copy_from"] = snap[i].CopyFrom;
					}
					list.Add(dictionary);
				}
				return new Dictionary<string, object>
				{
					["game"] = gtaRoot,
					["keys"] = keys,
					["cache"] = FlagsCache,
					["items"] = list,
					["out"] = Path.Combine(dir, "flags.rpf")
				};
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				string text = (Str(r, "sha256") ?? "").ToLowerInvariant();
				List<string> list2 = (from f in Arr(r, "files")
					select ((f.ValueKind == JsonValueKind.String) ? f.GetString() : Str(f, "name")) ?? "" into f
					select f.ToLowerInvariant()).OrderBy((string f) => f, StringComparer.Ordinal).ToList();
				rec.Mg = $"{mg.Rpf.Length} Б, файлов {mgFiles.Count}, sha {Cut(mgSha)}";
				rec.Core = $"{Num(r, "bytes")} Б, файлов {list2.Count}, sha {Cut(text)}";
				string text2 = ListDiff("файлы", mgFiles, list2);
				if (text2 != null)
				{
					list.Add(text2);
				}
				if (text != mgSha)
				{
					list.Add($"flags.rpf: C# {mg.Rpf.Length} Б {Cut(mgSha)}, ядро {Num(r, "bytes")} Б {Cut(text)}");
				}
				return list;
			});
		}
		catch
		{
		}
	}

	public static void GpsMarkerCell(string icon, (int Width, int Height, byte[] Rgba)? picture, byte[]? mg, long mgMs)
	{
		try
		{
			if (Off || string.IsNullOrEmpty(icon))
			{
				return;
			}
			(int, int, byte[])? tuple;
			if (picture.HasValue)
			{
				(int, int, byte[]) valueOrDefault = picture.GetValueOrDefault();
				if (valueOrDefault.Item3 != null)
				{
					tuple = (valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3.ToArray());
					goto IL_006d;
				}
			}
			tuple = null;
			goto IL_006d;
			IL_006d:
			(int, int, byte[])? pic = tuple;
			string text = icon;
			string text2;
			if (pic.HasValue)
			{
				(int, int, byte[]) valueOrDefault2 = pic.GetValueOrDefault();
				text2 = $" {valueOrDefault2.Item1}x{valueOrDefault2.Item2} {Cut(Sha(valueOrDefault2.Item3))}";
			}
			else
			{
				text2 = "";
			}
			string text3 = text + text2;
			lock (Gate)
			{
				if (!Seen.Add("gps.marker_cell|" + text3))
				{
					return;
				}
			}
			byte[] mgCell = mg?.ToArray();
			RunAsync("world.gps.marker_cell", text3, mgMs, null, (string dir) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["icon"] = icon,
					["out"] = Path.Combine(dir, "cell.rgba")
				};
				if (pic.HasValue)
				{
					(int, int, byte[]) valueOrDefault3 = pic.GetValueOrDefault();
					string text4 = Path.Combine(dir, "picture.rgba");
					File.WriteAllBytes(text4, valueOrDefault3.Item3);
					dictionary["picture"] = new Dictionary<string, object>
					{
						["rgba"] = text4,
						["w"] = valueOrDefault3.Item1,
						["h"] = valueOrDefault3.Item2
					};
				}
				return dictionary;
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				object obj2;
				if (!r.TryGetProperty("stock", out var value) || value.ValueKind != JsonValueKind.True)
				{
					string text4 = Str(r, "out");
					if (text4 != null && File.Exists(text4))
					{
						obj2 = File.ReadAllBytes(text4);
						goto IL_0045;
					}
				}
				obj2 = null;
				goto IL_0045;
				IL_0045:
				byte[] array = (byte[])obj2;
				rec.Mg = ((mgCell == null) ? "как в игре" : ("клетка " + Cut(Sha(mgCell))));
				rec.Core = ((array == null) ? "как в игре" : ("клетка " + Cut(Sha(array))));
				if (mgCell == null != (array == null))
				{
					list.Add("C# " + rec.Mg + ", ядро " + rec.Core);
				}
				else if (mgCell != null && !mgCell.AsSpan().SequenceEqual(array))
				{
					int num = 0;
					for (int i = 0; i < Math.Min(mgCell.Length, array.Length); i++)
					{
						if (mgCell[i] != array[i])
						{
							num++;
						}
					}
					list.Add($"клетка: байт {mgCell.Length}/{array.Length}, разных {num}");
				}
				return list;
			});
		}
		catch
		{
		}
	}

	private static Task RunAsync(string op, string name, long mgMs, string? mgError, Func<string, Dictionary<string, object?>> args, Func<JsonElement, WorldShadowRecord, List<string>?> compare)
	{
		Task task = Task.Run(async () =>
		{
			WorldShadowRecord rec = new WorldShadowRecord
			{
				Area = "maps",
				Op = op,
				Name = name,
				MgMs = mgMs,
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
					Directory.CreateDirectory(dir);
					Dictionary<string, object> args2 = args(dir);
					using CancellationTokenSource cts = new CancellationTokenSource(Timeout);
					Stopwatch sw = Stopwatch.StartNew();
					MgCoreResult mgCoreResult;
					try
					{
						mgCoreResult = await core.RunAsync(op, args2, null, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
					}
					catch (OperationCanceledException)
					{
						rec.CoreMs = sw.ElapsedMilliseconds;
						rec.Result = "timeout";
						rec.Key = "maps.shadow_late";
						rec.Detail = $"тень не успела за {Timeout.TotalSeconds:0} с";
						return;
					}
					rec.CoreMs = sw.ElapsedMilliseconds;
					if (!mgCoreResult.Ok)
					{
						rec.Key = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
						rec.Detail = mgCoreResult.Error?.Message;
						rec.Result = ((mgError != null) ? "both_refused" : "core_refused");
						return;
					}
					if (mgError != null)
					{
						rec.Result = "mg_failed";
						return;
					}
					List<string> list = compare(mgCoreResult.Result, rec);
					if (list == null)
					{
						return;
					}
					rec.Result = ((list.Count == 0) ? "equal" : "diff");
					if (list.Count > 0)
					{
						rec.Detail = string.Join("; ", list.Take(12)) + ((list.Count > 12) ? $"; и ещё {list.Count - 12}" : "");
					}
				}
				finally
				{
					Slots.Release();
				}
			}
			catch (Exception ex2)
			{
				rec.Result = "error";
				rec.Key = "maps.exception";
				rec.Detail = ex2.GetType().Name + ": " + ex2.Message;
			}
			finally
			{
				TryDelete(dir);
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
		return task;
	}

	private static string? ListDiff(string what, IReadOnlyList<string> mg, IReadOnlyList<string> core)
	{
		if (mg.SequenceEqual(core, StringComparer.Ordinal))
		{
			return null;
		}
		List<string> list = mg.Except(core, StringComparer.Ordinal).Take(4).ToList();
		List<string> list2 = core.Except(mg, StringComparer.Ordinal).Take(4).ToList();
		return $"{what}: C# {mg.Count}, ядро {core.Count}" + ((list.Count > 0) ? ("; только C#: " + string.Join(", ", list)) : "") + ((list2.Count > 0) ? ("; только ядро: " + string.Join(", ", list2)) : "");
	}

	private static string? KeysDir()
	{
		try
		{
			return GunSoundKeys.FindKeysDir();
		}
		catch
		{
			return null;
		}
	}

	private static IEnumerable<JsonElement> Arr(JsonElement e, string k)
	{
		if (!e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return Enumerable.Empty<JsonElement>();
		}
		return value.EnumerateArray();
	}

	private static string? Str(JsonElement e, string k)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}

	private static long Num(JsonElement e, string k)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return -1L;
		}
		return value.GetInt64();
	}

	private static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}

	private static string Cut(string s)
	{
		if (s.Length <= 12)
		{
			return s;
		}
		return s.Substring(0, 12);
	}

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
		CoreShadowJournal.Maps.Write(rec.ToLogLine(), rec.ToJson());
	}

	public static Task DrainAsync()
	{
		lock (Gate)
		{
			return Task.WhenAll(Running.ToArray());
		}
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null)
	{
		lock (Gate)
		{
			_tripped = null;
			Seen.Clear();
		}
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromMinutes(5.0);
	}
}
