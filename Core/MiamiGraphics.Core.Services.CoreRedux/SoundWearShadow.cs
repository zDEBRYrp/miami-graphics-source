using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.Clothing;
using MiamiGraphics.Core.Services.GunSounds;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class SoundWearShadow
{
	[StructLayout(LayoutKind.Sequential, Size = 1)]
	public readonly struct Hush : IDisposable
	{
		public void Dispose()
		{
			_hush--;
		}
	}

	public sealed class ArmorClearTicket
	{
		internal string Dir = "";

		internal Task? Ready;
	}

	internal const int MaxPending = 16;

	private static readonly SemaphoreSlim Slots = new SemaphoreSlim(1);

	private static readonly object Gate = new object();

	private static readonly List<Task> Running = new List<Task>();

	private static string? _tripped;

	private static int _pending;

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	[ThreadStatic]
	private static int _hush;

	private static readonly HashSet<string> SeenState = new HashSet<string>(StringComparer.Ordinal);

	private static readonly SemaphoreSlim IndexGate = new SemaphoreSlim(1);

	private static string? _ixHandle;

	private static string? _ixGame;

	private static string? _ixFp;

	private static string? _audioCacheOverride;

	private static readonly HashSet<string> SeenLayers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static readonly HashSet<string> SeenSkip = new HashSet<string>(StringComparer.Ordinal);

	public const string SoundCustomPreviewFlag = "sound_custom_preview";

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(3.0);

	internal static long MaxInput { get; set; } = 268435456L;

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_soundwear_shadow");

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

	public static bool Hushed => _hush > 0;

	internal static string AudioCacheDir
	{
		get
		{
			string text = _audioCacheOverride;
			if (text == null)
			{
				string rootOverride = _rootOverride;
				if (rootOverride == null)
				{
					return Path.Combine(AppDataRoot.CacheRoot, "core_audio");
				}
				text = Path.Combine(rootOverride, "audio-cache");
			}
			return text;
		}
	}

	public static Hush Quiet()
	{
		_hush++;
		return default;
	}

	public static bool Off(string op)
	{
		if (!Hushed && SoundWearShadowSwitch.DisabledReason(op) == null)
		{
			return TrippedBy != null;
		}
		return true;
	}

	public static void SoundReplace(string name, byte[] bank, IReadOnlyDictionary<uint, WavPcm> waves, int maxRate, IReadOnlyCollection<uint>? drop, byte[]? mgOut, AwcReplaceReport? report, string? mgError, long mgMs)
	{
		try
		{
			if (Off("weapons.sound_replace") || bank.LongLength > MaxInput)
			{
				return;
			}
			byte[] input = bank.ToArray();
			List<KeyValuePair<uint, WavPcm>> list = waves.ToList();
			List<uint> dropList = drop?.ToList();
			string key = AwcKeyHex();
			Launch("weapons.sound_replace", $"{name} waves={list.Count}" + ((dropList != null && dropList.Count > 0) ? $" drop={dropList.Count}" : "") + ((maxRate > 0) ? $" max_rate={maxRate}" : ""), mgMs, mgError, (string dir) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["bank"] = Put(dir, "bank.awc", input),
					["out"] = Path.Combine(dir, "out.awc"),
					["waves"] = Waves(dir, list)
				};
				if (maxRate > 0)
				{
					dictionary["max_rate"] = maxRate;
				}
				if (dropList != null && dropList.Count > 0)
				{
					dictionary["drop"] = ((IEnumerable<uint>)dropList).Select((Func<uint, object>)((uint d) => d)).ToArray();
				}
				if (key != null)
				{
					dictionary["awc_key"] = key;
				}
				return dictionary;
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list2 = new List<string>();
				if (report != null && r.TryGetProperty("report", out var value))
				{
					Report(report, value, list2);
				}
				BankBytes(mgOut, r, name, rec, list2);
				return list2;
			});
		}
		catch
		{
		}
	}

	public static void SoundFit(string container, byte[] bank, IReadOnlyDictionary<uint, WavPcm> waves, long residentGrowth, byte[]? mgOut, GunSoundSfxBankReport? report, string? mgError, long mgMs)
	{
		try
		{
			if (Off("weapons.sound_fit") || bank.LongLength > MaxInput)
			{
				return;
			}
			byte[] input = bank.ToArray();
			List<KeyValuePair<uint, WavPcm>> list = waves.ToList();
			string key = AwcKeyHex();
			Launch("weapons.sound_fit", $"{container} waves={list.Count}", mgMs, mgError, (string dir) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["bank"] = Put(dir, "bank.awc", input),
					["container"] = container,
					["out"] = Path.Combine(dir, "out.awc"),
					["waves"] = Waves(dir, list)
				};
				if (residentGrowth > 0)
				{
					dictionary["resident_growth"] = residentGrowth;
				}
				if (key != null)
				{
					dictionary["awc_key"] = key;
				}
				return dictionary;
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list2 = new List<string>();
				long num = Int(r, "limit");
				long num2 = Int(r, "rate_cap");
				double num3 = ((r.TryGetProperty("trim", out var value) && value.ValueKind == JsonValueKind.Number) ? value.GetDouble() : double.NaN);
				if (report != null)
				{
					if (num != report.Limit)
					{
						list2.Add($"limit C# {report.Limit}, ядро {num}");
					}
					if (num2 != report.RateCap)
					{
						list2.Add($"rate_cap C# {report.RateCap}, ядро {num2}");
					}
					if (!(Math.Abs(num3 - report.Trim) <= 1E-06))
					{
						list2.Add("trim C# " + F(report.Trim) + ", ядро " + F(num3));
					}
					if (report.Waves != null && r.TryGetProperty("report", out var value2))
					{
						Report(report.Waves, value2, list2);
					}
					rec.Note = $"limit={num} rate_cap={num2} trim={F(num3)}";
				}
				BankBytes(mgOut, r, container, rec, list2);
				return list2;
			});
		}
		catch
		{
		}
	}

	public static void SoundMute(string name, byte[] pack, byte[]? stock, byte[]? mgOut, IReadOnlyCollection<uint> muted, long mgMs)
	{
		try
		{
			if (Off("weapons.sound_mute") || pack.LongLength > MaxInput)
			{
				return;
			}
			byte[] input = pack.ToArray();
			byte[] stockCopy = stock?.ToArray();
			List<uint> mgMuted = muted.OrderBy((uint x) => x).ToList();
			string key = AwcKeyHex();
			Launch("weapons.sound_mute", name + ((stock == null) ? " без стока" : ""), mgMs, null, (string dir) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["bank"] = Put(dir, "bank.awc", input),
					["out"] = Path.Combine(dir, "out.awc")
				};
				if (stockCopy != null)
				{
					dictionary["stock"] = Put(dir, "stock.awc", stockCopy);
				}
				if (key != null)
				{
					dictionary["awc_key"] = key;
				}
				return dictionary;
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				List<uint> list2 = ((r.TryGetProperty("muted", out var value) && value.ValueKind == JsonValueKind.Array) ? (from x in value.EnumerateArray()
					select x.GetUInt32() into x
					orderby x
					select x).ToList() : new List<uint>());
				rec.Mg = $"muted={mgMuted.Count}" + ((mgOut == null) ? " без файла" : "");
				rec.Core = $"muted={list2.Count}" + (r.TryGetProperty("out", out var value2) ? "" : " без файла");
				if (!mgMuted.SequenceEqual(list2))
				{
					list.Add($"muted C# [{Ids(mgMuted)}], ядро [{Ids(list2)}]");
				}
				if (mgOut == null != !r.TryGetProperty("out", out value2))
				{
					list.Add("файл: C# " + ((mgOut == null) ? "нет" : "есть") + ", ядро наоборот");
				}
				else if (mgOut != null)
				{
					BankBytes(mgOut, r, name, rec, list, keepMg: true);
				}
				return list;
			});
		}
		catch
		{
		}
	}

	public static void SoundMeasure(string name, byte[] bank, (int Header, int Metadata, int Data) mg, int streams, bool encrypted, long mgMs)
	{
		try
		{
			if (Off("weapons.sound_measure") || bank.LongLength > MaxInput)
			{
				return;
			}
			byte[] input = bank.ToArray();
			string key = AwcKeyHex();
			Launch("weapons.sound_measure", name, mgMs, null, (string dir) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object> { ["bank"] = Put(dir, "bank.awc", input) };
				if (key != null)
				{
					dictionary["awc_key"] = key;
				}
				return dictionary;
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				Num(r, "header", mg.Header, "header", list);
				Num(r, "metadata", mg.Metadata, "metadata", list);
				Num(r, "data", mg.Data, "data", list);
				Num(r, "streams", streams, "streams", list);
				bool flag = r.TryGetProperty("encrypted", out var value) && value.ValueKind == JsonValueKind.True;
				if (flag != encrypted)
				{
					list.Add($"encrypted C# {encrypted}, ядро {flag}");
				}
				rec.Mg = $"header={mg.Header} metadata={mg.Metadata} data={mg.Data} streams={streams} encrypted={encrypted}";
				rec.Core = $"header={Int(r, "header")} metadata={Int(r, "metadata")} data={Int(r, "data")} streams={Int(r, "streams")} encrypted={flag}";
				return list;
			});
		}
		catch
		{
		}
	}

	public static void Hair(byte[] live, string mgMode, bool? noSquash, byte[]? original, byte[]? mgNext, string? mgError, long mgMs)
	{
		try
		{
			if (Off("wear.hair") || live.LongLength > MaxInput)
			{
				return;
			}
			byte[] input = live.ToArray();
			Launch("wear.hair", "classify", mgMs, null, (string dir) => new Dictionary<string, object>
			{
				["op"] = "classify",
				["yed"] = Put(dir, "ambient.yed", input)
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				string text = (r.TryGetProperty("mode", out var value) ? value.GetString() : null);
				rec.Mg = mgMode;
				rec.Core = text;
				return (!string.Equals(text, mgMode, StringComparison.OrdinalIgnoreCase)) ? new List<string> { "mode C# " + mgMode + ", ядро " + text } : new List<string>();
			});
			if (!noSquash.HasValue)
			{
				return;
			}
			bool patch = noSquash == true;
			byte[] orig = original?.ToArray();
			string name;
			if (patch)
			{
				name = "patch";
			}
			else
			{
				name = ((orig == null) ? "unpatch" : "unpatch original");
			}
			Launch("wear.hair", name, mgMs, mgError, (string dir) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["op"] = (patch ? "patch" : "unpatch"),
					["yed"] = Put(dir, "ambient.yed", input),
					["out"] = Path.Combine(dir, "out.yed")
				};
				if (!patch && orig != null)
				{
					dictionary["original"] = Put(dir, "original.yed", orig);
				}
				return dictionary;
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				byte[] array = File.ReadAllBytes(r.GetProperty("out").GetString());
				string text = Sha(mgNext);
				string text2 = Sha(array);
				rec.Mg = $"size={mgNext.Length} sha={text.Substring(0, 12)}";
				rec.Core = $"size={array.Length} sha={text2.Substring(0, 12)} mode={(r.TryGetProperty("mode", out var value) ? value.GetString() : "?")}";
				if (text == text2)
				{
					return list;
				}
				if (HairSquashFix.DataOf(mgNext).AsSpan().SequenceEqual(HairSquashFix.DataOf(array)))
				{
					rec.Note = "данные ресурса те же, сжатие другое";
				}
				else
				{
					list.Add("данные ambient.yed другие");
				}
				return list;
			});
		}
		catch
		{
		}
	}

	public static ArmorClearTicket? ArmorClearBefore(string root, IReadOnlyList<string> armorPaths)
	{
		try
		{
			if (Off("wear.armor_clear"))
			{
				return null;
			}
			ArmorClearTicket armorClearTicket = new ArmorClearTicket
			{
				Dir = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12))
			};
			string text = Path.Combine(armorClearTicket.Dir, "redux");
			long num = 0L;
			string fullPath = Path.GetFullPath(Path.Combine(root, "patch_files"));
			string[] array = new string[2] { "component_map.json", "manifest.json" };
			foreach (string path in array)
			{
				string text2 = Path.Combine(root, path);
				if (File.Exists(text2))
				{
					Directory.CreateDirectory(text);
					File.Copy(text2, Path.Combine(text, path), overwrite: true);
				}
			}
			foreach (string armorPath in armorPaths)
			{
				string fullPath2 = Path.GetFullPath(Path.Combine(fullPath, armorPath.Replace('/', Path.DirectorySeparatorChar)));
				if (fullPath2.StartsWith(fullPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath2))
				{
					num += new FileInfo(fullPath2).Length;
					if (num > MaxInput)
					{
						Write(new WorldShadowRecord
						{
							Area = "wear",
							Op = "wear.armor_clear",
							Name = Path.GetFileName(root),
							Result = "skipped",
							Key = "wear.input_too_big"
						});
						TryDelete(armorClearTicket.Dir);
						return null;
					}
					string text3 = Path.Combine(text, "patch_files", Path.GetRelativePath(fullPath, fullPath2));
					Directory.CreateDirectory(Path.GetDirectoryName(text3));
					File.Copy(fullPath2, text3, overwrite: true);
				}
			}
			return armorClearTicket;
		}
		catch
		{
			return null;
		}
	}

	public static void ArmorClearAfter(ArmorClearTicket? t, string root, bool noArmor, IReadOnlyList<string> cleared, IReadOnlyDictionary<string, (long Size, string Sha)>? manifest, string? mgError, long mgMs)
	{
		if (t == null)
		{
			return;
		}
		try
		{
			string path = Path.Combine(root, "patch_files");
			Dictionary<string, string> mg = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (string item in cleared)
			{
				string path2 = Path.Combine(path, item.Replace('/', Path.DirectorySeparatorChar));
				mg[Norm(item)] = (File.Exists(path2) ? Sha(File.ReadAllBytes(path2)) : "нет файла");
			}
			Launch("wear.armor_clear", $"{Path.GetFileName(root.TrimEnd('\\', '/'))} cleared={cleared.Count}", mgMs, mgError, (string _) => new Dictionary<string, object>
			{
				["root"] = Path.Combine(t.Dir, "redux"),
				["keys"] = KeysDir()
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				bool flag = r.TryGetProperty("no_armor", out var value) && value.ValueKind == JsonValueKind.True;
				Dictionary<string, (string, long)> dictionary = new Dictionary<string, (string, long)>(StringComparer.OrdinalIgnoreCase);
				if (r.TryGetProperty("cleared", out var value2) && value2.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item2 in value2.EnumerateArray())
					{
						dictionary[Norm(item2.GetProperty("path").GetString())] = (item2.GetProperty("sha256").GetString().ToLowerInvariant(), Int(item2, "size"));
					}
				}
				rec.Mg = $"no_armor={noArmor} cleared={mg.Count}";
				rec.Core = $"no_armor={flag} cleared={dictionary.Count}";
				if (r.TryGetProperty("skipped", out var value3) && value3.ValueKind == JsonValueKind.Array && value3.GetArrayLength() > 0)
				{
					rec.Note = "skipped: " + string.Join(", ", from s in value3.EnumerateArray()
						select s.GetProperty("path").GetString() + "=" + s.GetProperty("reason").GetString());
				}
				if (flag != noArmor)
				{
					list.Add($"no_armor C# {noArmor}, ядро {flag}");
				}
				foreach (string item3 in mg.Keys.Except(dictionary.Keys))
				{
					list.Add("только C# " + item3);
				}
				foreach (string item4 in dictionary.Keys.Except(mg.Keys))
				{
					list.Add("только ядро " + item4);
				}
				foreach (string item5 in mg.Keys.Intersect(dictionary.Keys, StringComparer.OrdinalIgnoreCase))
				{
					if (mg[item5] != dictionary[item5].Item1)
					{
						list.Add($"{item5}: sha C# {Cut(mg[item5])}, ядро {Cut(dictionary[item5].Item1)}");
					}
					if (manifest != null && manifest.TryGetValue(item5, out (long, string) value4) && (value4.Item2.ToLowerInvariant() != dictionary[item5].Item1 || value4.Item1 != dictionary[item5].Item2))
					{
						list.Add($"{item5}: манифест C# {value4.Item1}/{Cut(value4.Item2)}, ядро {dictionary[item5].Item2}/{Cut(dictionary[item5].Item1)}");
					}
				}
				return list;
			}, t.Dir);
		}
		catch
		{
			TryDelete(t.Dir);
		}
	}

	public static void Pack(string outPath, IDictionary<string, IList<SyntheticArmorRpfBuilder.FileEntry>> folders, string? mgError, long mgMs)
	{
		try
		{
			if (Off("wear.pack") || folders.Values.Where((IList<SyntheticArmorRpfBuilder.FileEntry> v) => v != null).SelectMany((IList<SyntheticArmorRpfBuilder.FileEntry> v) => v).Sum((Func<SyntheticArmorRpfBuilder.FileEntry, long>)((SyntheticArmorRpfBuilder.FileEntry e) => (e?.FileBytes?.Length).GetValueOrDefault())) > MaxInput)
			{
				return;
			}
			List<(string Name, List<(string FileName, byte[] Bytes, bool IsResource)> Files)> copy = folders.Select((KeyValuePair<string, IList<SyntheticArmorRpfBuilder.FileEntry>> kv) => (Name: kv.Key, Files: (from e in kv.Value ?? new List<SyntheticArmorRpfBuilder.FileEntry>()
				where e != null
				select (FileName: e.FileName, Bytes: e.FileBytes?.ToArray() ?? Array.Empty<byte>(), IsResource: e.IsResource)).ToList())).ToList();
			byte[] mgBytes = ((mgError == null && File.Exists(outPath)) ? File.ReadAllBytes(outPath) : null);
			string name = Path.GetFileName(outPath);
			int value = copy.Sum(((string Name, List<(string FileName, byte[] Bytes, bool IsResource)> Files) f) => f.Files.Count);
			Launch("wear.pack", $"{name} folders={copy.Count} files={value}", mgMs, mgError ?? ((mgBytes == null) ? "нет файла C#" : null), (string dir) =>
			{
				int n = 0;
				object[] value2 = ((IEnumerable<(string, List<(string, byte[], bool)>)>)copy).Select((Func<(string, List<(string, byte[], bool)>), object>)(((string Name, List<(string FileName, byte[] Bytes, bool IsResource)> Files) f) => new Dictionary<string, object>
				{
					["name"] = f.Name,
					["files"] = ((IEnumerable<(string, byte[], bool)>)f.Files).Select((Func<(string, byte[], bool), object>)(((string FileName, byte[] Bytes, bool IsResource) e) => new Dictionary<string, object>
					{
						["name"] = e.FileName,
						["path"] = Put(dir, $"f{n++}.bin", e.Bytes),
						["resource"] = e.IsResource
					})).ToArray()
				})).ToArray();
				return new Dictionary<string, object>
				{
					["out"] = Path.Combine(dir, "out", name),
					["folders"] = value2
				};
			}, (JsonElement r, WorldShadowRecord rec) => ArchiveSame(mgBytes, r.GetProperty("out").GetString(), rec, r));
		}
		catch
		{
		}
	}

	public static byte[]? ExpandBefore(string rpf)
	{
		try
		{
			if (Off("wear.armor_expand") || !File.Exists(rpf) || new FileInfo(rpf).Length > MaxInput)
			{
				return null;
			}
			return File.ReadAllBytes(rpf);
		}
		catch
		{
			return null;
		}
	}

	public static void ExpandAfter(byte[]? before, string rpf, bool mgChanged, string? mgError, long mgMs)
	{
		if (before == null)
		{
			return;
		}
		try
		{
			byte[] mgBytes = ((mgChanged && File.Exists(rpf)) ? File.ReadAllBytes(rpf) : null);
			string name = Path.GetFileName(rpf);
			Launch("wear.armor_expand", name, mgMs, mgError, (string dir) => new Dictionary<string, object>
			{
				["rpf"] = Put(dir, name, before),
				["out"] = Path.Combine(dir, "out", name),
				["keys"] = KeysDir()
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				bool flag = r.TryGetProperty("changed", out var value) && value.ValueKind == JsonValueKind.True;
				string text = (r.TryGetProperty("reason", out var value2) ? value2.GetString() : null);
				rec.Mg = $"changed={mgChanged}";
				rec.Core = $"changed={flag}" + ((text == null) ? "" : (" reason=" + text));
				if (r.TryGetProperty("filled", out var value3) && value3.ValueKind == JsonValueKind.Array && value3.GetArrayLength() > 0)
				{
					rec.Note = "filled: " + string.Join(", ", from x in value3.EnumerateArray()
						select x.GetProperty("folder").GetString() + "<-" + x.GetProperty("donor").GetString());
				}
				if (flag != mgChanged)
				{
					return new List<string> { $"changed C# {mgChanged}, ядро {flag}" };
				}
				return (!flag) ? new List<string>() : ArchiveSame(mgBytes, r.GetProperty("out").GetString(), rec, r);
			});
		}
		catch
		{
		}
	}

	internal static void Report(AwcReplaceReport mg, JsonElement core, List<string> diffs)
	{
		Num(core, "bytes_before", mg.BytesBefore, "bytes_before", diffs);
		Num(core, "bytes_after", mg.BytesAfter, "bytes_after", diffs);
		List<uint> list = (core.TryGetProperty("missing", out var value) ? (from x in value.EnumerateArray()
			select x.GetUInt32() into x
			orderby x
			select x).ToList() : new List<uint>());
		if (!mg.Missing.OrderBy((uint x) => x).SequenceEqual(list))
		{
			diffs.Add($"missing C# [{Ids(mg.Missing)}], ядро [{Ids(list)}]");
		}
		Dictionary<uint, JsonElement> dictionary = (core.TryGetProperty("replaced", out var value2) ? value2.EnumerateArray().ToDictionary((JsonElement x) => x.GetProperty("id").GetUInt32()) : new Dictionary<uint, JsonElement>());
		foreach (AwcReplacedWave item in mg.Replaced)
		{
			if (!dictionary.TryGetValue(item.StreamId, out var value3))
			{
				diffs.Add($"0x{item.StreamId:X8}: нет у ядра");
				continue;
			}
			List<string> list2 = new List<string>();
			if (!SameCodec(item.Codec, value3.GetProperty("codec")))
			{
				list2.Add($"codec {item.Codec}/{value3.GetProperty("codec")}");
			}
			if (Int(value3, "rate") != item.SampleRate)
			{
				list2.Add($"rate {item.SampleRate}/{Int(value3, "rate")}");
			}
			if (Int(value3, "old_samples") != item.OldSamples)
			{
				list2.Add($"old_samples {item.OldSamples}/{Int(value3, "old_samples")}");
			}
			if (Int(value3, "new_samples") != item.NewSamples)
			{
				list2.Add($"new_samples {item.NewSamples}/{Int(value3, "new_samples")}");
			}
			if (!Db(item.PeakDb, value3, "peak_db"))
			{
				list2.Add($"peak_db {F(item.PeakDb)}/{value3.GetProperty("peak_db")}");
			}
			if (!Db(item.OldPeakDb, value3, "old_peak_db"))
			{
				list2.Add($"old_peak_db {F(item.OldPeakDb)}/{value3.GetProperty("old_peak_db")}");
			}
			if (list2.Count > 0)
			{
				diffs.Add($"0x{item.StreamId:X8}: " + string.Join(", ", list2) + " (C#/ядро)");
			}
		}
		foreach (uint item2 in dictionary.Keys.Except(mg.Replaced.Select((AwcReplacedWave w) => w.StreamId)))
		{
			diffs.Add($"0x{item2:X8}: только у ядра");
		}
	}

	private static bool SameCodec(string mg, JsonElement core)
	{
		if (core.ValueKind == JsonValueKind.String)
		{
			return string.Equals(core.GetString(), mg, StringComparison.OrdinalIgnoreCase);
		}
		if (core.ValueKind == JsonValueKind.Number && Enum.TryParse<AwcCodecType>(mg, ignoreCase: true, out var result))
		{
			return core.GetInt64() == (long)result;
		}
		return false;
	}

	private static bool Db(double mg, JsonElement c, string k)
	{
		double num = ((c.TryGetProperty(k, out var value) && value.ValueKind == JsonValueKind.Number) ? value.GetDouble() : double.NegativeInfinity);
		if (double.IsInfinity(mg) || double.IsInfinity(num))
		{
			return double.IsInfinity(mg) == double.IsInfinity(num);
		}
		return Math.Abs(mg - num) <= 0.01;
	}

	private static void BankBytes(byte[] mg, JsonElement r, string name, WorldShadowRecord rec, List<string> diffs, bool keepMg = false)
	{
		byte[] array = File.ReadAllBytes(r.GetProperty("out").GetString());
		string text = Sha(mg);
		string text2 = Sha(array);
		if (!keepMg || rec.Mg == null)
		{
			rec.Mg = $"size={mg.Length} sha={text.Substring(0, 12)}";
		}
		else
		{
			rec.Mg += $" size={mg.Length} sha={text.Substring(0, 12)}";
		}
		if (rec.Core == null)
		{
			rec.Core = $"size={array.Length} sha={text2.Substring(0, 12)}";
		}
		else
		{
			rec.Core += $" size={array.Length} sha={text2.Substring(0, 12)}";
		}
		long num = Int(r, "size");
		if (num >= 0 && num != array.Length)
		{
			diffs.Add($"ответ ядра size {num}, файл {array.Length}");
		}
		if (text == text2)
		{
			return;
		}
		int count = diffs.Count;
		try
		{
			AwcFile awcFile = AwcWaveReplacer.Load(mg, name);
			AwcFile awcFile2 = AwcWaveReplacer.Load(array, name);
			if (awcFile.WholeFileEncrypted != awcFile2.WholeFileEncrypted)
			{
				diffs.Add($"шифр C# {awcFile.WholeFileEncrypted}, ядро {awcFile2.WholeFileEncrypted}");
			}
			Dictionary<uint, AwcStream> dictionary = (awcFile.Streams ?? Array.Empty<AwcStream>()).ToDictionary((AwcStream s) => s.StreamInfo?.Id ?? 0);
			Dictionary<uint, AwcStream> dictionary2 = (awcFile2.Streams ?? Array.Empty<AwcStream>()).ToDictionary((AwcStream s) => s.StreamInfo?.Id ?? 0);
			if (dictionary.Count != dictionary2.Count)
			{
				diffs.Add($"потоков C# {dictionary.Count}, ядро {dictionary2.Count}");
			}
			foreach (var (num3, awcStream2) in dictionary)
			{
				if (diffs.Count - count >= 8)
				{
					break;
				}
				if (!dictionary2.TryGetValue(num3, out var value))
				{
					diffs.Add($"0x{num3:X8}: нет у ядра");
					continue;
				}
				List<string> list = new List<string>();
				if (awcStream2.FormatChunk?.Codec != value.FormatChunk?.Codec)
				{
					list.Add($"codec {awcStream2.FormatChunk?.Codec}/{value.FormatChunk?.Codec}");
				}
				if (awcStream2.FormatChunk?.SamplesPerSecond != value.FormatChunk?.SamplesPerSecond)
				{
					list.Add($"rate {awcStream2.FormatChunk?.SamplesPerSecond}/{value.FormatChunk?.SamplesPerSecond}");
				}
				if (awcStream2.FormatChunk?.Samples != value.FormatChunk?.Samples)
				{
					list.Add($"samples {awcStream2.FormatChunk?.Samples}/{value.FormatChunk?.Samples}");
				}
				byte[] array2 = awcStream2.DataChunk?.Data ?? Array.Empty<byte>();
				byte[] array3 = value.DataChunk?.Data ?? Array.Empty<byte>();
				if (!array2.AsSpan().SequenceEqual(array3))
				{
					list.Add($"данные {array2.Length}/{array3.Length} Б");
				}
				if (list.Count > 0)
				{
					diffs.Add($"0x{num3:X8}: " + string.Join(", ", list) + " (C#/ядро)");
				}
			}
			foreach (uint item in dictionary2.Keys.Except(dictionary.Keys))
			{
				if (diffs.Count - count < 8)
				{
					diffs.Add($"0x{item:X8}: только у ядра");
					continue;
				}
				break;
			}
		}
		catch (Exception ex)
		{
			diffs.Add("банк не разобрать: " + ex.GetType().Name);
		}
		if (diffs.Count == count)
		{
			diffs.Add($"байты банка другие (sha C# {text.Substring(0, 12)}, ядро {text2.Substring(0, 12)}), потоки те же");
		}
	}

	private static List<string> ArchiveSame(byte[] mg, string corePath, WorldShadowRecord rec, JsonElement r)
	{
		List<string> list = new List<string>();
		byte[] array = File.ReadAllBytes(corePath);
		string text = Sha(mg);
		string text2 = Sha(array);
		rec.Mg = ((rec.Mg == null) ? "" : (rec.Mg + " ")) + $"size={mg.Length} sha={text.Substring(0, 12)}";
		string obj = ((rec.Core == null) ? "" : (rec.Core + " "));
		string text3 = $"size={array.Length} sha={text2.Substring(0, 12)}";
		string obj2 = (r.TryGetProperty("files", out var value) ? $" files={value}" : "");
		long num = Int(r, "skipped_empty");
		rec.Core = obj + text3 + obj2 + ((num > 0) ? $" skipped_empty={num}" : "");
		if (text == text2)
		{
			return list;
		}
		list.Add($"байты архива другие (C# {mg.Length}, ядро {array.Length})");
		try
		{
			string text4 = Path.Combine(Path.GetDirectoryName(corePath), "mg_" + Path.GetFileName(corePath));
			File.WriteAllBytes(text4, mg);
			RpfEntryDigest.Comparison comparison = RpfEntryDigest.Compare(RpfEntryDigest.Of(text4), RpfEntryDigest.Of(corePath));
			list.Add(comparison.Equal ? "записи те же" : ("записи: " + comparison.Detail));
		}
		catch (Exception ex)
		{
			list.Add("записи не прочитать: " + ex.GetType().Name);
		}
		return list;
	}

	public static void HitPatch(byte[] dat54, IReadOnlyCollection<string> parts, byte[]? categories, byte[]? mgOut, string? mgError, long mgMs)
	{
		try
		{
			if (Off("weapons.hit_sounds_patch"))
			{
				return;
			}
			byte[] input = dat54.ToArray();
			byte[] cats = categories?.ToArray();
			string[] partList = parts.ToArray();
			string mine = ((mgOut == null) ? null : Sha(mgOut));
			Launch("weapons.hit_sounds_patch", "parts=" + string.Join(",", partList) + ((cats == null) ? " без категорий" : ""), mgMs, mgError, (string dir) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["dat54"] = Put(dir, "sounds.dat54.rel", input),
					["out"] = Path.Combine(dir, "out.rel"),
					["parts"] = ((IEnumerable<string>)partList).Select((Func<string, object>)((string p) => p)).ToArray()
				};
				if (cats != null)
				{
					dictionary["categories"] = Put(dir, "categories.dat22.rel", cats);
				}
				return dictionary;
			}, (JsonElement r, WorldShadowRecord rec) => SameFile(mine, r, rec));
		}
		catch
		{
		}
	}

	public static void HitUnpatch(byte[] live, byte[] baseDat54, byte[]? mgOut, string? mgError, long mgMs)
	{
		try
		{
			if (!Off("weapons.hit_sounds_unpatch"))
			{
				byte[] l = live.ToArray();
				byte[] b = baseDat54.ToArray();
				string mine = ((mgOut == null) ? null : Sha(mgOut));
				Launch("weapons.hit_sounds_unpatch", "sounds.dat54.rel", mgMs, mgError, (string dir) => new Dictionary<string, object>
				{
					["live"] = Put(dir, "live.rel", l),
					["base"] = Put(dir, "base.rel", b),
					["out"] = Path.Combine(dir, "out.rel")
				}, (JsonElement r, WorldShadowRecord rec) => SameFile(mine, r, rec));
			}
		}
		catch
		{
		}
	}

	public static void HitState(byte[] dat54, byte[]? reference, IReadOnlyList<string> mgParts, bool? mgSame, long mgMs)
	{
		try
		{
			if (Off("weapons.hit_sounds_state"))
			{
				return;
			}
			string item = Sha(dat54) + "|" + ((reference == null) ? "" : Sha(reference));
			lock (Gate)
			{
				if (!SeenState.Add(item))
				{
					return;
				}
			}
			byte[] input = dat54.ToArray();
			byte[] refCopy = reference?.ToArray();
			List<string> parts = mgParts.ToList();
			Launch("weapons.hit_sounds_state", (reference == null) ? "parts" : "parts+same", mgMs, null, (string dir) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object> { ["dat54"] = Put(dir, "sounds.dat54.rel", input) };
				if (refCopy != null)
				{
					dictionary["base"] = Put(dir, "base.rel", refCopy);
				}
				return dictionary;
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				List<string> list2 = ((r.TryGetProperty("parts", out var value) && value.ValueKind == JsonValueKind.Array) ? (from x in value.EnumerateArray()
					select x.GetString()).ToList() : new List<string>());
				rec.Mg = "parts=[" + string.Join(",", parts) + "]" + ((!mgSame.HasValue) ? "" : $" same={mgSame}");
				rec.Core = "parts=[" + string.Join(",", list2) + "]";
				if (!parts.SequenceEqual(list2))
				{
					list.Add($"parts C# [{string.Join(",", parts)}], ядро [{string.Join(",", list2)}]");
				}
				if (mgSame.HasValue)
				{
					bool valueOrDefault = mgSame == true;
					bool flag = r.TryGetProperty("same_except_hits", out var value2) && value2.ValueKind == JsonValueKind.True;
					rec.Core += $" same={flag}";
					if (flag != valueOrDefault)
					{
						list.Add($"same_except_hits C# {valueOrDefault}, ядро {flag}");
					}
				}
				return list;
			});
		}
		catch
		{
		}
	}

	public static void Timecodes(float[] mono, int rate, IReadOnlyList<SoundVideoReference>? refs, IReadOnlyList<SoundVideoSegment> mg, long mgMs)
	{
		try
		{
			if (Off("weapons.timecodes") || (long)mono.Length * 4L > MaxInput)
			{
				return;
			}
			float[] pcm = mono.ToArray();
			List<SoundVideoReference> refList = refs?.ToList();
			List<(double StartSec, double EndSec, double TimecodeSec, int Shots, int MedianIntervalMs, string WeaponKey, string Mode, double Score)> mine = mg.Select((SoundVideoSegment s) => (StartSec: s.StartSec, EndSec: s.EndSec, TimecodeSec: s.TimecodeSec, Shots: s.Shots, MedianIntervalMs: s.MedianIntervalMs, WeaponKey: s.WeaponKey, Mode: s.Mode, Score: s.Score)).ToList();
			Launch("weapons.timecodes", $"{(double)pcm.Length / (double)rate:0.#} с, refs={refList?.Count ?? 0}", mgMs, null, (string dir) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["pcm"] = PutF(dir, "in.f32", pcm),
					["rate"] = rate
				};
				if (refList != null && refList.Count > 0)
				{
					int n = 0;
					dictionary["refs"] = ((IEnumerable<SoundVideoReference>)refList).Select((Func<SoundVideoReference, object>)((SoundVideoReference x) => new Dictionary<string, object>
					{
						["weapon"] = x.WeaponKey,
						["mode"] = x.Mode,
						["pcm"] = PutF(dir, $"r{n++}.f32", x.Wave),
						["rate"] = x.SampleRate,
						["is_auto"] = x.IsAuto,
						["fire_rate_ms"] = x.FireRateMs
					})).ToArray();
				}
				return dictionary;
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				List<JsonElement> list2 = ((r.TryGetProperty("segments", out var value) && value.ValueKind == JsonValueKind.Array) ? value.EnumerateArray().ToList() : new List<JsonElement>());
				rec.Mg = $"отрезков {mine.Count}";
				rec.Core = $"отрезков {list2.Count}";
				if (list2.Count != mine.Count)
				{
					list.Add($"отрезков C# {mine.Count}, ядро {list2.Count}");
					return list;
				}
				for (int i = 0; i < mine.Count; i++)
				{
					(double, double, double, int, int, string, string, double) tuple = mine[i];
					JsonElement e = list2[i];
					List<string> list3 = new List<string>();
					if (!Eq(tuple.Item1, D(e, "start_sec")))
					{
						list3.Add("start " + F(tuple.Item1) + "/" + F(D(e, "start_sec")));
					}
					if (!Eq(tuple.Item2, D(e, "end_sec")))
					{
						list3.Add("end " + F(tuple.Item2) + "/" + F(D(e, "end_sec")));
					}
					if (!Eq(tuple.Item3, D(e, "timecode_sec")))
					{
						list3.Add("timecode " + F(tuple.Item3) + "/" + F(D(e, "timecode_sec")));
					}
					if (tuple.Item4 != (long)D(e, "shots"))
					{
						list3.Add($"shots {tuple.Item4}/{D(e, "shots")}");
					}
					if (tuple.Item5 != (long)D(e, "median_interval_ms"))
					{
						list3.Add($"median {tuple.Item5}/{D(e, "median_interval_ms")}");
					}
					if (!string.Equals(tuple.Item6, S(e, "weapon"), StringComparison.Ordinal))
					{
						list3.Add("weapon " + (tuple.Item6 ?? "-") + "/" + (S(e, "weapon") ?? "-"));
					}
					if (tuple.Item6 != null && !string.Equals(tuple.Item7, S(e, "mode"), StringComparison.Ordinal))
					{
						list3.Add("mode " + tuple.Item7 + "/" + S(e, "mode"));
					}
					if (tuple.Item6 != null && !Eq(tuple.Item8, D(e, "score")))
					{
						list3.Add("score " + F(tuple.Item8) + "/" + F(D(e, "score")));
					}
					if (list3.Count > 0)
					{
						list.Add($"[{i}] " + string.Join(", ", list3));
					}
				}
				return list;
			});
		}
		catch
		{
		}
		static double D(JsonElement e, string k)
		{
			if (!e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Number)
			{
				return double.NaN;
			}
			return value.GetDouble();
		}
		static bool Eq(double a, double b)
		{
			return Math.Abs(a - b) <= 1E-06 * Math.Max(1.0, Math.Abs(a));
		}
		static string? S(JsonElement e, string k)
		{
			if (!e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.String)
			{
				return null;
			}
			return value.GetString();
		}
	}

	private static string? AudioCacheArg()
	{
		try
		{
			string audioCacheDir = AudioCacheDir;
			Directory.CreateDirectory(audioCacheDir);
			return audioCacheDir;
		}
		catch
		{
			return null;
		}
	}

	internal static string? DiskOf(JsonElement r)
	{
		if (!r.TryGetProperty("audio", out var value) || value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("disk", out var value2) || value2.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value2.GetString();
	}

	private static string IndexHandle(string game)
	{
		IndexGate.Wait();
		try
		{
			string text;
			try
			{
				text = GunSoundGameIndex.Fingerprint(Path.GetFullPath(game));
			}
			catch
			{
				text = "";
			}
			if (_ixHandle != null && string.Equals(_ixGame, game, StringComparison.OrdinalIgnoreCase) && _ixFp == text)
			{
				return _ixHandle;
			}
			MgCore? mgCore = _load().Core ?? throw new InvalidOperationException("ядро не загружено");
			CloseIndex(mgCore);
			string text2 = Path.Combine(Root, "index-cache");
			Directory.CreateDirectory(text2);
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["game"] = game,
				["cache"] = text2,
				["textures"] = false
			};
			string text3 = KeysDir();
			if (text3 != null)
			{
				dictionary["keys"] = text3;
			}
			MgCoreResult result = mgCore.RunAsync("index.open", dictionary).GetAwaiter().GetResult();
			if (!result.Ok)
			{
				throw new InvalidOperationException("index.open: " + (result.Error?.Key ?? $"code_{result.Code}"));
			}
			_ixHandle = result.Result.GetProperty("handle").GetString();
			_ixGame = game;
			_ixFp = text;
			return _ixHandle;
		}
		finally
		{
			IndexGate.Release();
		}
	}

	private static void CloseIndex(MgCore? core)
	{
		string ixHandle = _ixHandle;
		_ixHandle = null;
		_ixGame = null;
		_ixFp = null;
		if (ixHandle == null || core == null)
		{
			return;
		}
		try
		{
			core.RunAsync("index.close", new Dictionary<string, object> { ["handle"] = ixHandle }).GetAwaiter().GetResult();
		}
		catch
		{
		}
	}

	private static void SkipOnce(string op, string name, string key, string detail, long mgMs)
	{
		lock (Gate)
		{
			if (!SeenSkip.Add(op + "|" + key))
			{
				return;
			}
		}
		Write(new WorldShadowRecord
		{
			Area = "sound",
			Op = op,
			Name = name,
			Result = "skipped",
			Key = key,
			Detail = detail,
			MgMs = mgMs
		});
	}

	public static void Preview(string gtaRoot, string weaponKey, string mode, int burst, bool tail, bool banks, GunSoundBankSpec? spec, byte[]? mg, string? mgError, long mgMs)
	{
		try
		{
			if (Off("weapons.sound_preview"))
			{
				return;
			}
			string text = weaponKey + "/" + mode + ((burst > 1) ? ($" x{burst}" + (tail ? " tail" : "")) : "");
			if (banks && (object)spec == null)
			{
				SkipOnce("weapons.sound_preview", text, "sound.preview_banks", "банки-основа MG (чистые копии sfx, бэкапы awc) ядру не передаются", mgMs);
				return;
			}
			GunSoundWeaponTarget t = GunSoundTargets.Load().TryGet(weaponKey);
			if (t == null)
			{
				return;
			}
			string mine = ((mg == null) ? null : Sha(mg));
			Launch("weapons.sound_preview", text + (((object)spec == null) ? "" : " banks"), mgMs, mgError, (string dir) => PreviewArgs(gtaRoot, weaponKey, mode, burst, tail, t, dir, spec), (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				string text2 = ((r.GetProperty("items")[0].TryGetProperty("file", out var value) && value.ValueKind == JsonValueKind.Object && value.TryGetProperty("sha256", out var value2)) ? value2.GetString() : null);
				rec.Mg = ((mine == null) ? "звука нет" : Cut(mine));
				rec.Core = ((text2 == null) ? "звука нет" : Cut(text2));
				rec.Detail = "disk=" + (DiskOf(r) ?? "-");
				if (!string.Equals(mine, text2, StringComparison.OrdinalIgnoreCase))
				{
					list.Add("WAV C# " + ((mine == null) ? "нет" : Cut(mine)) + ", ядро " + ((text2 == null) ? "нет" : Cut(text2)));
				}
				return list;
			});
		}
		catch
		{
		}
	}

	private static Dictionary<string, object?> PreviewArgs(string gtaRoot, string weaponKey, string mode, int burst, bool tail, GunSoundWeaponTarget t, string dir, GunSoundBankSpec? spec = null)
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object>
		{
			["weapon"] = weaponKey,
			["mode"] = mode,
			["settings"] = t.SettingsHash,
			["is_auto"] = t.IsAuto,
			["interval_ms"] = t.AudioIntervalMs,
			["fields"] = ((IEnumerable<KeyValuePair<string, string>>)t.Fields).ToDictionary((Func<KeyValuePair<string, string>, string>)((KeyValuePair<string, string> kv) => kv.Key), (Func<KeyValuePair<string, string>, object>)((KeyValuePair<string, string> kv) => kv.Value)),
			["out"] = Path.Combine(dir, "preview.wav")
		};
		if (burst > 1)
		{
			dictionary["burst"] = burst;
			dictionary["tail"] = tail;
		}
		Dictionary<string, object> dictionary2 = new Dictionary<string, object>();
		dictionary2["handle"] = IndexHandle(gtaRoot);
		dictionary2["items"] = new object[1] { dictionary };
		Dictionary<string, object> dictionary3 = dictionary2;
		string text = KeysDir();
		if (text != null)
		{
			dictionary3["keys"] = text;
		}
		string text2 = AudioCacheArg();
		if (text2 != null)
		{
			dictionary3["audio_cache"] = text2;
		}
		string text3 = AwcKeyHex();
		if (text3 != null)
		{
			dictionary3["awc_key"] = text3;
		}
		spec?.AddArgs(dictionary3);
		return dictionary3;
	}

	public static bool TryPreviewCore(string gtaRoot, string weaponKey, string mode, int burst, bool tail, bool banks, GunSoundBankSpec? spec, out byte[]? wav)
	{
		wav = null;
		if ((banks && (object)spec == null) || !CorePrimary.On("sound_preview"))
		{
			return false;
		}
		string name = weaponKey + "/" + mode + ((burst > 1) ? ($" x{burst}" + (tail ? " tail" : "")) : "");
		WorldShadowRecord worldShadowRecord = new WorldShadowRecord
		{
			Area = "sound",
			Op = "weapons.sound_preview",
			Name = name,
			Note = "основной путь ядра"
		};
		string text = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			GunSoundWeaponTarget gunSoundWeaponTarget = GunSoundTargets.Load().TryGet(weaponKey);
			if (gunSoundWeaponTarget == null)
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
				CorePrimary.Log("sound_preview", worldShadowRecord);
				return false;
			}
			worldShadowRecord.CoreVersion = CoreReduxDll.BuildOf(core);
			Directory.CreateDirectory(text);
			using CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(Timeout);
			MgCoreResult result = core.RunAsync("weapons.sound_preview", PreviewArgs(gtaRoot, weaponKey, mode, burst, tail, gunSoundWeaponTarget, text, spec), null, cancellationTokenSource.Token).GetAwaiter().GetResult();
			worldShadowRecord.CoreMs = stopwatch.ElapsedMilliseconds;
			if (!result.Ok)
			{
				worldShadowRecord.Result = "core_refused";
				worldShadowRecord.Key = result.Error?.Key ?? $"core.code_{result.Code}";
				worldShadowRecord.Detail = Scrub(result.Error?.Message) + "; путь C#";
				Write(worldShadowRecord);
				CorePrimary.Log("sound_preview", worldShadowRecord);
				return false;
			}
			wav = ((result.Result.GetProperty("items")[0].TryGetProperty("file", out var value) && value.ValueKind == JsonValueKind.Object) ? File.ReadAllBytes(value.GetProperty("out").GetString()) : null);
			worldShadowRecord.Result = "primary";
			worldShadowRecord.Core = ((wav == null) ? "звука нет" : Cut(Sha(wav)));
			worldShadowRecord.Detail = "disk=" + (DiskOf(result.Result) ?? "-");
			Write(worldShadowRecord);
			CorePrimary.Log("sound_preview", worldShadowRecord);
			return true;
		}
		catch (Exception ex)
		{
			wav = null;
			worldShadowRecord.Result = "error";
			worldShadowRecord.Key = "sound.primary_exception";
			worldShadowRecord.Detail = ex.GetType().Name + ": " + Scrub(ex.Message) + "; путь C#";
			Write(worldShadowRecord);
			CorePrimary.Log("sound_preview", worldShadowRecord);
			return false;
		}
		finally
		{
			TryDelete(text);
		}
	}

	public static bool TryCustomPreviewCore(string gtaRoot, string weaponKey, string mode, WavPcm wave, int burst, bool tail, out byte[]? wav)
	{
		wav = null;
		if (!CorePrimary.On("sound_custom_preview") || wave.IsEmpty)
		{
			return false;
		}
		string name = $"{weaponKey}/{mode} x{Math.Clamp(burst, 1, 60)}" + (tail ? " tail" : "");
		WorldShadowRecord worldShadowRecord = new WorldShadowRecord
		{
			Area = "sound",
			Op = "weapons.sound_custom_preview",
			Name = name,
			Note = "основной путь ядра"
		};
		string text = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			GunSoundWeaponTarget gunSoundWeaponTarget = GunSoundTargets.Load().TryGet(weaponKey);
			if (gunSoundWeaponTarget == null)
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
				CorePrimary.Log("sound_custom_preview", worldShadowRecord);
				return false;
			}
			worldShadowRecord.CoreVersion = CoreReduxDll.BuildOf(core);
			Directory.CreateDirectory(text);
			string text2 = Path.Combine(text, "wave.pcm");
			File.WriteAllBytes(text2, MemoryMarshal.AsBytes(wave.Samples.AsSpan()).ToArray());
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["weapon"] = weaponKey,
				["mode"] = mode,
				["settings"] = gunSoundWeaponTarget.SettingsHash,
				["is_auto"] = gunSoundWeaponTarget.IsAuto,
				["interval_ms"] = gunSoundWeaponTarget.AudioIntervalMs,
				["fields"] = ((IEnumerable<KeyValuePair<string, string>>)gunSoundWeaponTarget.Fields).ToDictionary((Func<KeyValuePair<string, string>, string>)((KeyValuePair<string, string> kv) => kv.Key), (Func<KeyValuePair<string, string>, object>)((KeyValuePair<string, string> kv) => kv.Value)),
				["pcm"] = text2,
				["rate"] = wave.SampleRate,
				["burst"] = Math.Clamp(burst, 1, 60),
				["tail"] = tail,
				["out"] = Path.Combine(text, "preview.wav")
			};
			Dictionary<string, object> dictionary2 = new Dictionary<string, object>();
			dictionary2["handle"] = IndexHandle(gtaRoot);
			dictionary2["items"] = new object[1] { dictionary };
			Dictionary<string, object> dictionary3 = dictionary2;
			string text3 = KeysDir();
			if (text3 != null)
			{
				dictionary3["keys"] = text3;
			}
			string text4 = AwcKeyHex();
			if (text4 != null)
			{
				dictionary3["awc_key"] = text4;
			}
			string text5 = AudioCacheArg();
			if (text5 != null)
			{
				dictionary3["audio_cache"] = text5;
			}
			using CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(Timeout);
			MgCoreResult result = core.RunAsync("weapons.sound_custom_preview", dictionary3, null, cancellationTokenSource.Token).GetAwaiter().GetResult();
			worldShadowRecord.CoreMs = stopwatch.ElapsedMilliseconds;
			if (!result.Ok)
			{
				worldShadowRecord.Result = "core_refused";
				worldShadowRecord.Key = result.Error?.Key ?? $"core.code_{result.Code}";
				worldShadowRecord.Detail = Scrub(result.Error?.Message) + "; путь C#";
				Write(worldShadowRecord);
				CorePrimary.Log("sound_custom_preview", worldShadowRecord);
				return false;
			}
			wav = ((result.Result.GetProperty("items")[0].TryGetProperty("file", out var value) && value.ValueKind == JsonValueKind.Object) ? File.ReadAllBytes(value.GetProperty("out").GetString()) : null);
			worldShadowRecord.Result = "primary";
			worldShadowRecord.Core = ((wav == null) ? "звука нет" : Cut(Sha(wav)));
			worldShadowRecord.Detail = "disk=" + (DiskOf(result.Result) ?? "-");
			Write(worldShadowRecord);
			CorePrimary.Log("sound_custom_preview", worldShadowRecord);
			return true;
		}
		catch (Exception ex)
		{
			wav = null;
			worldShadowRecord.Result = "error";
			worldShadowRecord.Key = "sound.primary_exception";
			worldShadowRecord.Detail = ex.GetType().Name + ": " + Scrub(ex.Message) + "; путь C#";
			Write(worldShadowRecord);
			CorePrimary.Log("sound_custom_preview", worldShadowRecord);
			return false;
		}
		finally
		{
			TryDelete(text);
		}
	}

	private static Dictionary<string, object?> LayersArgs(string game, string weaponKey, string mode, GunSoundTargets targets, GunSoundBankSpec? spec, string dir, GunSoundStructureSpec? structure = null)
	{
		string text = Path.Combine(dir, "gun_sound_targets.json");
		File.WriteAllText(text, targets.ToJson());
		Dictionary<string, object> dictionary = new Dictionary<string, object>
		{
			["handle"] = IndexHandle(game),
			["targets"] = text,
			["weapon"] = weaponKey,
			["mode"] = mode
		};
		string text2 = KeysDir();
		if (text2 != null)
		{
			dictionary["keys"] = text2;
		}
		string text3 = AudioCacheArg();
		if (text3 != null)
		{
			dictionary["audio_cache"] = text3;
		}
		string text4 = AwcKeyHex();
		if (text4 != null)
		{
			dictionary["awc_key"] = text4;
		}
		spec?.AddArgs(dictionary);
		if ((object)structure != null)
		{
			dictionary["structure"] = structure.ToArg();
		}
		return dictionary;
	}

	public static bool TryLayersCore(GunSoundGameIndex index, string weaponKey, string mode, GunSoundTargets targets, bool banks, GunSoundBankSpec? spec, out GunSoundShotAnalysis? analysis, GunSoundStructureSpec? structure = null)
	{
		analysis = null;
		if ((banks && (object)spec == null) || !CorePrimary.On("sound_layers"))
		{
			return false;
		}
		GunSoundWeaponTarget gunSoundWeaponTarget = targets.TryGet(weaponKey);
		if (gunSoundWeaponTarget == null)
		{
			return false;
		}
		WorldShadowRecord worldShadowRecord = new WorldShadowRecord
		{
			Area = "sound",
			Op = "weapons.sound_layers",
			Name = weaponKey + "/" + mode + (((object)spec == null) ? "" : " banks") + (((object)structure == null) ? "" : " structure"),
			Note = "основной путь ядра"
		};
		string text = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				worldShadowRecord.Result = "core_unavailable";
				worldShadowRecord.Key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				Write(worldShadowRecord);
				CorePrimary.Log("sound_layers", worldShadowRecord);
				return false;
			}
			worldShadowRecord.CoreVersion = CoreReduxDll.BuildOf(core);
			Directory.CreateDirectory(text);
			using CancellationTokenSource cancellationTokenSource = new CancellationTokenSource(Timeout);
			MgCoreResult result = core.RunAsync("weapons.sound_layers", LayersArgs(index.GtaRoot, weaponKey, mode, targets, spec, text, structure), null, cancellationTokenSource.Token).GetAwaiter().GetResult();
			worldShadowRecord.CoreMs = stopwatch.ElapsedMilliseconds;
			if (!result.Ok)
			{
				worldShadowRecord.Result = "core_refused";
				worldShadowRecord.Key = result.Error?.Key ?? $"core.code_{result.Code}";
				worldShadowRecord.Detail = Scrub(result.Error?.Message) + "; путь C#";
				Write(worldShadowRecord);
				CorePrimary.Log("sound_layers", worldShadowRecord);
				return false;
			}
			JsonElement it = result.Result.GetProperty("items").EnumerateArray().FirstOrDefault((JsonElement x) => string.Equals(Str(x, "mode"), mode, StringComparison.Ordinal));
			analysis = ((it.ValueKind == JsonValueKind.Object) ? LayersOf(it, weaponKey, mode, gunSoundWeaponTarget.IsAuto) : null);
			worldShadowRecord.Result = "primary";
			worldShadowRecord.Core = ((analysis == null) ? "нет слоёв" : $"{analysis.Field} слоёв {analysis.Layers.Count}");
			worldShadowRecord.Detail = "disk=" + (DiskOf(result.Result) ?? "-");
			Write(worldShadowRecord);
			CorePrimary.Log("sound_layers", worldShadowRecord);
			return true;
		}
		catch (Exception ex)
		{
			analysis = null;
			worldShadowRecord.Result = "error";
			worldShadowRecord.Key = "sound.primary_exception";
			worldShadowRecord.Detail = ex.GetType().Name + ": " + Scrub(ex.Message) + "; путь C#";
			Write(worldShadowRecord);
			CorePrimary.Log("sound_layers", worldShadowRecord);
			return false;
		}
		finally
		{
			TryDelete(text);
		}
	}

	internal static GunSoundShotAnalysis? LayersOf(JsonElement it, string weaponKey, string mode, bool isAuto)
	{
		if (!it.TryGetProperty("layers", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return null;
		}
		GunSoundShotAnalysis gunSoundShotAnalysis = new GunSoundShotAnalysis
		{
			Weapon = weaponKey,
			Mode = mode,
			Field = (Str(it, "field") ?? ""),
			FieldHash = ((it.TryGetProperty("field_hash", out var value2) && value2.ValueKind == JsonValueKind.Number) ? value2.GetUInt32() : 0u),
			IsAuto = isAuto
		};
		foreach (JsonElement item in value.EnumerateArray())
		{
			GunSoundLayer gunSoundLayer = new GunSoundLayer
			{
				Id = (Str(item, "id") ?? ""),
				Node = ((item.TryGetProperty("node", out var value3) && value3.ValueKind == JsonValueKind.Number) ? value3.GetUInt32() : 0u),
				Part = (Str(item, "part") ?? "single"),
				PathPitchCents = (int)Num(item, "path_pitch_cents"),
				PathVolumeDb = Dbl(item, "path_volume_db"),
				DurationMs = (int)Num(item, "duration_ms"),
				Share = Dbl(item, "share"),
				SampleRate = (int)Num(item, "sample_rate"),
				Guns = (int)Num(item, "guns"),
				Rank = (int)Num(item, "rank"),
				Main = (item.TryGetProperty("main", out var value4) && value4.ValueKind == JsonValueKind.True)
			};
			if (item.TryGetProperty("variations", out var value5) && value5.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item2 in value5.EnumerateArray())
				{
					gunSoundLayer.Variations.Add((from k in item2.EnumerateArray()
						select new GunSoundWaveKey(Str(k, "bank") ?? "", k.GetProperty("id").GetUInt32())).ToList());
				}
			}
			gunSoundShotAnalysis.Layers.Add(gunSoundLayer);
		}
		return gunSoundShotAnalysis;
	}

	public static void Layers(GunSoundGameIndex index, string weaponKey, string mode, GunSoundTargets targets, bool banks, GunSoundBankSpec? spec, GunSoundShotAnalysis? mg, string? mgError, long mgMs, GunSoundStructureSpec? structure = null)
	{
		try
		{
			if (Off("weapons.sound_layers"))
			{
				return;
			}
			string text = weaponKey + "/" + mode;
			if (banks && (object)spec == null)
			{
				SkipOnce("weapons.sound_layers", text, "sound.layers_banks", "банки-основа MG (чистые копии sfx, бэкапы awc) ядру не передаются", mgMs);
				return;
			}
			if ((object)spec != null)
			{
				text += " banks";
			}
			if ((object)structure != null)
			{
				text += " structure";
			}
			lock (Gate)
			{
				if (!SeenLayers.Add(index.GtaRoot + "|" + text))
				{
					return;
				}
			}
			string game = index.GtaRoot;
			(string Field, uint FieldHash, List<(string Id, uint Node, string Part, string Vars, int Channels, int PathPitchCents, double PathVolumeDb, int DurationMs, double Share, int SampleRate, int Guns, int Rank, bool Main)> Layers)? mine = ((mg == null) ? (((string, uint, List<(string, uint, string, string, int, int, double, int, double, int, int, int, bool)>)?)null) : new (string, uint, List<(string, uint, string, string, int, int, double, int, double, int, int, int, bool)>)?((mg.Field, mg.FieldHash, mg.Layers.Select((GunSoundLayer l) => (Id: l.Id, Node: l.Node, Part: l.Part, Vars: string.Join(";", l.Variations.Select((List<GunSoundWaveKey> v) => string.Join(",", v.Select((GunSoundWaveKey k) => $"{k.Container}#{k.StreamId}")))), Channels: l.Channels, PathPitchCents: l.PathPitchCents, PathVolumeDb: l.PathVolumeDb, DurationMs: l.DurationMs, Share: l.Share, SampleRate: l.SampleRate, Guns: l.Guns, Rank: l.Rank, Main: l.Main)).ToList())));
			Launch("weapons.sound_layers", text, mgMs, mgError, (string dir) => LayersArgs(game, weaponKey, mode, targets, spec, dir, structure), (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				JsonElement e = r.GetProperty("items").EnumerateArray().FirstOrDefault((JsonElement x) => string.Equals(Str(x, "mode"), mode, StringComparison.Ordinal));
				List<JsonElement> list2 = ((e.ValueKind == JsonValueKind.Object && e.TryGetProperty("layers", out var value) && value.ValueKind == JsonValueKind.Array) ? value.EnumerateArray().ToList() : null);
				rec.Mg = ((!mine.HasValue) ? "нет слоёв" : $"{mine.Value.Field} слоёв {mine.Value.Layers.Count}");
				rec.Core = ((list2 == null) ? "нет слоёв" : $"{Str(e, "field")} слоёв {list2.Count}");
				rec.Detail = "disk=" + (DiskOf(r) ?? "-");
				if (!mine.HasValue != (list2 == null))
				{
					list.Add("слои: C# " + ((!mine.HasValue) ? "нет" : "есть") + ", ядро " + ((list2 == null) ? "нет" : "есть"));
					return list;
				}
				if (!mine.HasValue)
				{
					return list;
				}
				(string, uint, List<(string, uint, string, string, int, int, double, int, double, int, int, int, bool)>) value2 = mine.Value;
				if (value2.Item1 != Str(e, "field"))
				{
					list.Add("поле C# " + value2.Item1 + ", ядро " + Str(e, "field"));
				}
				if (value2.Item3.Count != list2.Count)
				{
					list.Add($"слоёв C# {value2.Item3.Count}, ядро {list2.Count}");
					return list;
				}
				for (int num = 0; num < list2.Count; num++)
				{
					(string, uint, string, string, int, int, double, int, double, int, int, int, bool) tuple = value2.Item3[num];
					JsonElement e2 = list2[num];
					string b = ((e2.TryGetProperty("variations", out var value3) && value3.ValueKind == JsonValueKind.Array) ? string.Join(";", from v in value3.EnumerateArray()
						select string.Join(",", from k in v.EnumerateArray()
							select $"{Str(k, "bank")}#{Num(k, "id")}")) : "");
					List<string> list3 = new List<string>();
					if (tuple.Item1 != Str(e2, "id"))
					{
						list3.Add("id " + tuple.Item1 + "/" + Str(e2, "id"));
					}
					if (tuple.Item3 != Str(e2, "part"))
					{
						list3.Add("часть " + tuple.Item3 + "/" + Str(e2, "part"));
					}
					if (!string.Equals(tuple.Item4, b, StringComparison.OrdinalIgnoreCase))
					{
						list3.Add("вариации");
					}
					if (tuple.Item5 != Num(e2, "channels"))
					{
						list3.Add($"каналы {tuple.Item5}/{Num(e2, "channels")}");
					}
					if (tuple.Item6 != Num(e2, "path_pitch_cents"))
					{
						list3.Add($"питч {tuple.Item6}/{Num(e2, "path_pitch_cents")}");
					}
					if (tuple.Item7 != Dbl(e2, "path_volume_db"))
					{
						list3.Add($"громкость {tuple.Item7}/{Dbl(e2, "path_volume_db")}");
					}
					if (tuple.Item8 != Num(e2, "duration_ms"))
					{
						list3.Add($"длина {tuple.Item8}/{Num(e2, "duration_ms")}");
					}
					if (tuple.Item9 != Dbl(e2, "share"))
					{
						list3.Add($"доля {tuple.Item9:R}/{Dbl(e2, "share"):R}");
					}
					if (tuple.Item10 != Num(e2, "sample_rate"))
					{
						list3.Add($"частота {tuple.Item10}/{Num(e2, "sample_rate")}");
					}
					if (tuple.Item11 != Num(e2, "guns"))
					{
						list3.Add($"стволов {tuple.Item11}/{Num(e2, "guns")}");
					}
					if (tuple.Item12 != Num(e2, "rank"))
					{
						list3.Add($"очередь {tuple.Item12}/{Num(e2, "rank")}");
					}
					if (tuple.Item13 != (e2.TryGetProperty("main", out var value4) && value4.ValueKind == JsonValueKind.True))
					{
						list3.Add("главный");
					}
					if (list3.Count > 0)
					{
						list.Add($"[{num}] " + string.Join(", ", list3));
					}
				}
				return list;
			});
		}
		catch
		{
		}
	}

	public static void SfxSwap(string name, string? stock, string pack, bool packTemp, long mgMs)
	{
		try
		{
			if (Off("weapons.sfx_swap_plan"))
			{
				return;
			}
			if (stock == null || !File.Exists(stock))
			{
				SkipOnce("weapons.sfx_swap_plan", name, "sound.sfx_no_stock", "у C# нет бэкапа стока (файл игры был битый) - ядру не с чем сравнить", mgMs);
				return;
			}
			long stockLen = new FileInfo(stock).Length;
			long packLen = new FileInfo(pack).Length;
			if (stockLen > MaxInput || packLen > MaxInput)
			{
				Write(new WorldShadowRecord
				{
					Area = "sound",
					Op = "weapons.sfx_swap_plan",
					Name = name,
					Result = "skipped",
					Key = "sound.sfx_too_big",
					Detail = $"сток {stockLen} Б, пак {packLen} Б, предел {MaxInput} Б",
					MgMs = mgMs
				});
				return;
			}
			string dir = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
			Directory.CreateDirectory(dir);
			string packIn = pack;
			if (packTemp)
			{
				packIn = Path.Combine(dir, "pack", Path.GetFileName(stock));
				Directory.CreateDirectory(Path.GetDirectoryName(packIn));
				if (!CreateHardLinkW(packIn, pack, IntPtr.Zero))
				{
					TryDelete(dir);
					SkipOnce("weapons.sfx_swap_plan", name, "sound.sfx_pack_temp", "временный файл пака (заглушка щелчков) на другом томе - жёсткой ссылки нет", mgMs);
					return;
				}
			}
			(long stockLen, DateTime) stamp = (stockLen: stockLen, File.GetLastWriteTimeUtc(stock));
			string copy = Path.Combine(dir, "stock", Path.GetFileName(stock));
			Launch("weapons.sfx_swap_plan", name, mgMs, null, (string d) =>
			{
				Directory.CreateDirectory(Path.GetDirectoryName(copy));
				File.Copy(stock, copy);
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["game"] = copy,
					["pack"] = packIn,
					["out"] = Path.Combine(d, "out")
				};
				string text = KeysDir();
				if (text != null)
				{
					dictionary["keys"] = text;
				}
				return dictionary;
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				(long, DateTime) tuple = stamp;
				long length = new FileInfo(stock).Length;
				DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(stock);
				if (tuple.Item1 != length || tuple.Item2 != lastWriteTimeUtc)
				{
					rec.Result = "skipped";
					rec.Key = "sound.sfx_stock_raced";
					return (List<string>?)null;
				}
				int value = Arr(r, "changed");
				int value2 = Arr(r, "added");
				int value3 = Arr(r, "removed");
				long value4 = Num(r, "journal_bytes");
				rec.Mg = $"файл пака {packLen} Б, бэкап стока {stockLen} Б";
				rec.Core = $"изменено {value}, добавлено {value2}, удалено {value3}, как было {Num(r, "same")}, запись {Num(r, "write_bytes")} Б, журнал {value4} Б";
				MgCore core = _load().Core;
				string text = KeysDir();
				string text2 = Path.Combine(dir, "apply.journal");
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["rpf"] = copy,
					["journal"] = text2,
					["plan"] = r.GetProperty("plan"),
					["name"] = name
				};
				if (text != null)
				{
					dictionary["keys"] = text;
				}
				MgCoreResult result = core.RunAsync("rpf.apply", dictionary).GetAwaiter().GetResult();
				if (!result.Ok)
				{
					list.Add("rpf.apply: " + (result.Error?.Key ?? $"code_{result.Code}"));
					return list;
				}
				Dictionary<string, object> dictionary2 = new Dictionary<string, object>
				{
					["game"] = copy,
					["pack"] = packIn,
					["out"] = Path.Combine(dir, "out2")
				};
				if (text != null)
				{
					dictionary2["keys"] = text;
				}
				MgCoreResult result2 = core.RunAsync("weapons.sfx_swap_plan", dictionary2).GetAwaiter().GetResult();
				if (!result2.Ok)
				{
					list.Add("план после записи: " + (result2.Error?.Key ?? $"code_{result2.Code}"));
				}
				else
				{
					int num = Arr(result2.Result, "changed") + Arr(result2.Result, "added") + Arr(result2.Result, "removed");
					if (num > 0)
					{
						list.Add($"после записи ядра не как пак: записей {num} (изменено {Arr(result2.Result, "changed")}, добавлено {Arr(result2.Result, "added")}, удалено {Arr(result2.Result, "removed")})");
					}
				}
				MgCoreResult result3 = core.RunAsync("rpf.undo", new Dictionary<string, object>
				{
					["rpf"] = copy,
					["journal"] = text2
				}).GetAwaiter().GetResult();
				if (!result3.Ok)
				{
					list.Add("rpf.undo: " + (result3.Error?.Key ?? $"code_{result3.Code}"));
				}
				else if (!SameFileBytes(copy, stock))
				{
					list.Add("откат по журналу не вернул сток байт в байт");
				}
				long value5 = (File.Exists(text2) ? new FileInfo(text2).Length : (-1));
				rec.Core += $", файл журнала {value5} Б";
				return list;
			}, dir);
		}
		catch
		{
		}
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool CreateHardLinkW(string newFile, string existing, nint security);

	private static int Arr(JsonElement e, string k)
	{
		if (!e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return 0;
		}
		return value.GetArrayLength();
	}

	private static bool SameFileBytes(string a, string b)
	{
		using FileStream fileStream = File.OpenRead(a);
		using FileStream fileStream2 = File.OpenRead(b);
		if (fileStream.Length != fileStream2.Length)
		{
			return false;
		}
		using SHA256 sHA = SHA256.Create();
		using SHA256 sHA2 = SHA256.Create();
		return sHA.ComputeHash(fileStream).AsSpan().SequenceEqual(sHA2.ComputeHash(fileStream2));
	}

	private static string? Str(JsonElement e, string k)
	{
		if (!e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}

	private static long Num(JsonElement e, string k)
	{
		if (!e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return long.MinValue;
		}
		return value.GetInt64();
	}

	private static double Dbl(JsonElement e, string k)
	{
		if (!e.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return double.NaN;
		}
		return value.GetDouble();
	}

	private static List<string> SameFile(string mine, JsonElement r, WorldShadowRecord rec)
	{
		List<string> list = new List<string>();
		string text = ((r.TryGetProperty("out", out var value) && value.ValueKind == JsonValueKind.String && File.Exists(value.GetString())) ? Sha(File.ReadAllBytes(value.GetString())) : null);
		rec.Mg = Cut(mine);
		rec.Core = ((text == null) ? "без файла" : Cut(text));
		if (text != mine)
		{
			list.Add("sha256 C# " + Cut(mine) + ", ядро " + ((text == null) ? "-" : Cut(text)));
		}
		return list;
	}

	private static string PutF(string dir, string name, float[] samples)
	{
		string text = Path.Combine(dir, name);
		File.WriteAllBytes(text, MemoryMarshal.AsBytes(samples.AsSpan()).ToArray());
		return text;
	}

	private static void Launch(string op, string name, long mgMs, string? mgError, Func<string, Dictionary<string, object?>> args, Func<JsonElement, WorldShadowRecord, List<string>?> compare, string? keepDir = null)
	{
		string area = (SoundWearShadowSwitch.IsWear(op) ? "wear" : "sound");
		if (Interlocked.Increment(ref _pending) > 16)
		{
			Interlocked.Decrement(ref _pending);
			Write(new WorldShadowRecord
			{
				Area = area,
				Op = op,
				Name = name,
				Result = "skipped",
				Key = area + ".busy",
				MgMs = mgMs
			});
			if (keepDir != null)
			{
				TryDelete(keepDir);
			}
			return;
		}
		Task task = Task.Run(async () =>
		{
			WorldShadowRecord rec = new WorldShadowRecord
			{
				Area = area,
				Op = op,
				Name = name,
				MgMs = mgMs,
				MgError = mgError
			};
			string dir = keepDir ?? Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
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
							rec.Key = area + ".timeout";
							return;
						}
						rec.CoreMs = sw.ElapsedMilliseconds;
						if (!mgCoreResult.Ok)
						{
							rec.Key = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
							rec.Detail = Scrub(mgCoreResult.Error?.Message);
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
							rec.Detail = string.Join("; ", list);
						}
					}
					finally
					{
						Slots.Release();
					}
				}
			}
			catch (Exception ex2)
			{
				rec.Result = "error";
				rec.Key = area + ".exception";
				rec.Detail = ex2.GetType().Name + ": " + Scrub(ex2.Message);
			}
			finally
			{
				Interlocked.Decrement(ref _pending);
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
	}

	private static string? AwcKeyHex()
	{
		uint[] pC_AWC_KEY = GTA5Keys.PC_AWC_KEY;
		if (pC_AWC_KEY == null || pC_AWC_KEY.Length != 4)
		{
			return null;
		}
		byte[] array = new byte[16];
		for (int i = 0; i < 4; i++)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(array.AsSpan(i * 4), pC_AWC_KEY[i]);
		}
		return Convert.ToHexString(array);
	}

	private static string? Scrub(string? s)
	{
		if (s != null)
		{
			return Regex.Replace(s, "[0-9A-Fa-f]{32}", "<hex32>");
		}
		return null;
	}

	private static object[] Waves(string dir, List<KeyValuePair<uint, WavPcm>> waves)
	{
		List<object> list = new List<object>();
		int num = 0;
		foreach (var (num3, wavPcm2) in waves)
		{
			string text = Path.Combine(dir, $"w{num++}.pcm");
			File.WriteAllBytes(text, MemoryMarshal.AsBytes(wavPcm2.Samples.AsSpan()).ToArray());
			list.Add(new Dictionary<string, object>
			{
				["id"] = num3,
				["rate"] = wavPcm2.SampleRate,
				["pcm"] = text
			});
		}
		return list.ToArray();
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

	private static string Norm(string p)
	{
		return p.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
	}

	private static string Ids(IEnumerable<uint> ids)
	{
		return string.Join(",", ids.Select((uint i) => $"0x{i:X8}"));
	}

	private static string Cut(string s)
	{
		if (s.Length <= 12)
		{
			return s;
		}
		return s.Substring(0, 12);
	}

	private static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}

	private static string F(double v)
	{
		if (!double.IsNegativeInfinity(v))
		{
			return v.ToString("0.###", CultureInfo.InvariantCulture);
		}
		return "-inf";
	}

	private static long Int(JsonElement r, string k)
	{
		if (!r.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var value2))
		{
			return -1L;
		}
		return value2;
	}

	private static void Num(JsonElement r, string k, long want, string label, List<string> diffs)
	{
		long num = Int(r, k);
		if (num != want)
		{
			diffs.Add($"{label}: C# {want}, ядро {num}");
		}
	}

	private static string Put(string dir, string name, byte[] bytes)
	{
		string text = Path.Combine(dir, name);
		Directory.CreateDirectory(Path.GetDirectoryName(text));
		File.WriteAllBytes(text, bytes);
		return text;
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
				Console.WriteLine("[MgCore] sound/wear: тень звуков и одежды выключена до конца запуска: " + key + (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")")));
			}
			catch
			{
			}
		}
	}

	private static void Write(WorldShadowRecord rec)
	{
		((rec.Area == "wear") ? CoreShadowJournal.Wear : CoreShadowJournal.Sound).Write(rec.ToLogLine(), rec.ToJson());
	}

	internal static void ReopenIndexForTests()
	{
		IndexGate.Wait();
		try
		{
			CloseIndex(_load().Core);
		}
		finally
		{
			IndexGate.Release();
		}
	}

	internal static void UseAudioCacheForTests(string? dir)
	{
		_audioCacheOverride = dir;
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null)
	{
		lock (Gate)
		{
			_tripped = null;
			SeenState.Clear();
			SeenLayers.Clear();
			SeenSkip.Clear();
		}
		IndexGate.Wait();
		try
		{
			CloseIndex((_ixHandle == null) ? null : _load().Core);
		}
		catch
		{
		}
		finally
		{
			IndexGate.Release();
		}
		Interlocked.Exchange(ref _pending, 0);
		_audioCacheOverride = null;
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromMinutes(3.0);
		MaxInput = 268435456L;
	}
}
