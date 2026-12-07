using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.GunSounds;
using SharpDX;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class GunsmithShadow
{
	public readonly record struct Wish(string Model, string Bone, string? Component);

	public sealed class ShrinkTap
	{
		internal readonly Stopwatch Sw = Stopwatch.StartNew();

		internal readonly Dictionary<string, (bool Changed, long Before, long After)> Items = new Dictionary<string, (bool, long, long)>(StringComparer.OrdinalIgnoreCase);

		internal readonly HashSet<string> Copied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		internal string SourceName = "miami_weapon.rpf";

		internal long Target = 100663296L;

		internal ShrinkTap? Prev;
	}

	public sealed class PrepareTicket
	{
		internal readonly Stopwatch Sw = Stopwatch.StartNew();

		internal string Where = "";

		internal bool Shrink;

		internal long Target = 100663296L;

		internal float Scale = 1f;

		internal Dictionary<string, float> PerGun = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

		internal List<KeyValuePair<string, byte[]>> Inputs = new List<KeyValuePair<string, byte[]>>();

		internal readonly Dictionary<string, (bool Changed, long Before, long After)> Shrunk = new Dictionary<string, (bool, long, long)>(StringComparer.OrdinalIgnoreCase);

		internal readonly Dictionary<string, bool> Scaled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
	}

	private static readonly object Gate = new object();

	private static readonly List<Task> Running = new List<Task>();

	private static readonly HashSet<string> SeenAttach = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static string? _tripped;

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	[ThreadStatic]
	private static ShrinkTap? _shrinkTap;

	internal static TimeSpan MetaLimit { get; set; } = TimeSpan.FromSeconds(30.0);

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(2.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_gunsmith_shadow");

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

	internal static long MaxPrepareBytes { get; set; } = 805306368L;

	public static bool Off(string op)
	{
		if (GunsmithShadowSwitch.DisabledReason(op) == null)
		{
			return TrippedBy != null;
		}
		return true;
	}

	public static void Points(string model, byte[]? live, IReadOnlyList<WeaponDefaultComponents.Point>? mg, long mgMs)
	{
		try
		{
			if (Off("gunsmith.weapon_points"))
			{
				return;
			}
			List<WeaponDefaultComponents.Point> mine = mg?.ToList();
			KeyValuePair<string, byte[]?>[] input = ((!WeaponDefaultComponents.Table.TryGetValue(model, out (string, string) value)) ? Array.Empty<KeyValuePair<string, byte[]>>() : new KeyValuePair<string, byte[]>[1]
			{
				new KeyValuePair<string, byte[]>(value.Item2, live)
			});
			RunAsync("gunsmith.weapon_points", model, mgMs, null, MetaLimit, (string dir) => new Dictionary<string, object>
			{
				["model"] = model,
				["rpf"] = Snap(dir, input),
				["keys"] = KeysDir()
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				bool flag = r.TryGetProperty("known", out var value2) && value2.ValueKind == JsonValueKind.True;
				bool flag2 = WeaponDefaultComponents.Table.ContainsKey(model);
				if (flag != flag2)
				{
					list.Add($"known: C# {flag2}, ядро {flag}");
				}
				List<JsonElement> list2 = ((r.TryGetProperty("points", out var value3) && value3.ValueKind == JsonValueKind.Array) ? value3.EnumerateArray().ToList() : null);
				if (mine == null != (list2 == null))
				{
					DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(18, 2);
					defaultInterpolatedStringHandler.AppendLiteral("points: C# ");
					defaultInterpolatedStringHandler.AppendFormatted((mine == null) ? "null" : ((object)mine.Count));
					defaultInterpolatedStringHandler.AppendLiteral(", ядро ");
					defaultInterpolatedStringHandler.AppendFormatted((list2 == null) ? "null" : ((object)list2.Count));
					list.Add(defaultInterpolatedStringHandler.ToStringAndClear());
					return list;
				}
				if (mine == null)
				{
					return list;
				}
				rec.Mg = $"точек {mine.Count}";
				rec.Core = $"точек {list2.Count}";
				if (mine.Count != list2.Count)
				{
					list.Add($"точек C# {mine.Count}, ядро {list2.Count}");
					return list;
				}
				for (int i = 0; i < mine.Count; i++)
				{
					WeaponDefaultComponents.Point point = mine[i];
					JsonElement e = list2[i];
					string text = Str(e, "bone");
					if (!string.Equals(point.Bone, text, StringComparison.Ordinal))
					{
						list.Add($"[{i}] кость {point.Bone}/{text}");
					}
					if (!string.Equals(point.Kind, Str(e, "kind"), StringComparison.Ordinal))
					{
						list.Add($"[{i}] вид {point.Kind}/{Str(e, "kind")}");
					}
					if (!string.Equals(point.Current, Str(e, "current"), StringComparison.Ordinal))
					{
						list.Add($"[{i}] текущий {point.Current ?? "-"}/{Str(e, "current") ?? "-"}");
					}
					List<(string, bool)> list3 = ((e.TryGetProperty("components", out var value4) && value4.ValueKind == JsonValueKind.Array) ? (from c in value4.EnumerateArray()
						select (Str(c, "name"), c.TryGetProperty("default", out var value5) && value5.ValueKind == JsonValueKind.True)).ToList() : new List<(string, bool)>());
					List<(string, bool)> list4 = point.Components.Select((WeaponDefaultComponents.Component c) => (c.Name, Default: c.Default)).ToList();
					if (!list4.SequenceEqual(list3))
					{
						list.Add($"[{i}] {point.Bone}: компоненты C# [{string.Join(",", list4.Select(((string, bool Default) c) => c.Item1 + (c.Default ? "*" : "")))}], ядро [{string.Join(",", list3.Select(((string, bool) c) => c.Item1 + (c.Item2 ? "*" : "")))}]");
					}
				}
				return list;
			});
		}
		catch
		{
		}
	}

	public static void Patches(IReadOnlyList<Wish> wishes, IReadOnlyDictionary<string, byte[]?> inputs, IReadOnlyDictionary<string, byte[]> mg, bool? mgMissing, long mgMs)
	{
		try
		{
			if (Off("gunsmith.weapon_patches") || wishes.Count == 0)
			{
				return;
			}
			List<Wish> list = wishes.ToList();
			List<KeyValuePair<string, byte[]>> input = inputs.ToList();
			Dictionary<string, string> mine = mg.ToDictionary((KeyValuePair<string, byte[]> p) => p.Key.Replace('\\', '/'), (KeyValuePair<string, byte[]> p) => Sha(p.Value), StringComparer.OrdinalIgnoreCase);
			RunAsync("gunsmith.weapon_patches", $"wishes={list.Count}", mgMs, null, MetaLimit, (string dir) => new Dictionary<string, object>
			{
				["wishes"] = ((IEnumerable<Wish>)list).Select((Func<Wish, object>)((Wish w) => new Dictionary<string, object>
				{
					["model"] = w.Model,
					["bone"] = w.Bone,
					["component"] = w.Component
				})).ToArray(),
				["rpf"] = Snap(dir, input),
				["keys"] = KeysDir(),
				["out_dir"] = Path.Combine(dir, "out")
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list2 = new List<string>();
				Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				if (r.TryGetProperty("written", out var value) && value.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item in value.EnumerateArray())
					{
						dictionary[(Str(item, "path") ?? "").Replace('\\', '/')] = Sha(File.ReadAllBytes(Str(item, "file")));
					}
				}
				List<string> list3 = ((r.TryGetProperty("wishes", out var value2) && value2.ValueKind == JsonValueKind.Array) ? value2.EnumerateArray().Select((JsonElement x) =>
				{
					string? text;
					if (x.ValueKind != JsonValueKind.String)
					{
						text = Str(x, "result");
						if (text == null)
						{
							return x.ToString();
						}
					}
					else
					{
						text = x.GetString();
					}
					return text;
				}).ToList() : new List<string>());
				foreach (string item2 in mine.Keys.Union(dictionary.Keys, StringComparer.OrdinalIgnoreCase))
				{
					bool flag = mine.TryGetValue(item2, out var value3);
					bool flag2 = dictionary.TryGetValue(item2, out var value4);
					if (!flag || !flag2)
					{
						list2.Add(item2 + ": только " + (flag ? "C#" : "ядро"));
					}
					else if (value3 != value4)
					{
						list2.Add($"{item2}: sha256 C# {value3.Substring(0, 12)}, ядро {value4.Substring(0, 12)}");
					}
				}
				bool flag3 = list3.Any((string f) =>
				{
					switch (f)
					{
					case "not_found":
					case "no_file":
					case "unknown_model":
						return true;
					default:
						return false;
					}
				});
				if (mgMissing.HasValue)
				{
					bool valueOrDefault = mgMissing == true;
					if (valueOrDefault != flag3)
					{
						list2.Add($"не найдено: C# {(valueOrDefault ? "да" : "нет")}, ядро [{string.Join(",", list3)}]");
					}
				}
				rec.Mg = $"файлов {mine.Count}" + ((mgMissing == true) ? ", не найдено" : "");
				rec.Core = $"файлов {dictionary.Count}, желания [{string.Join(",", list3)}]";
				return list2;
			});
		}
		catch
		{
		}
	}

	private static string Snap(string dir, IEnumerable<KeyValuePair<string, byte[]?>> files)
	{
		return ShadowRpfSnapshot.Write(Path.Combine(dir, "snap", "update.rpf"), ShadowRpfSnapshot.FromFiles(files));
	}

	public static List<Wish> Flatten(WeaponDefaultComponents.Wishes wishes)
	{
		return wishes.Weapons.Where((KeyValuePair<string, Dictionary<string, string>> kv) => kv.Value.Count > 0).SelectMany((KeyValuePair<string, Dictionary<string, string>> kv) => kv.Value.Select((KeyValuePair<string, string> p) => new Wish(kv.Key, p.Key, string.IsNullOrEmpty(p.Value) ? null : p.Value))).ToList();
	}

	public static void Attachments(string model, IReadOnlyList<string> mg)
	{
		try
		{
			if (Off("gunsmith.attachments"))
			{
				return;
			}
			lock (Gate)
			{
				if (!SeenAttach.Add(model))
				{
					return;
				}
			}
			AttachmentsCheck(model, mg, null);
		}
		catch
		{
		}
	}

	internal static Task AttachmentsCheck(string model, IReadOnlyList<string> mg, IReadOnlyList<string>? files)
	{
		List<string> mine = mg.ToList();
		List<string> fileList = files?.ToList();
		List<string> mineOf = fileList?.Select((string f) => GunAttachments.ModelOf(f, mine)).ToList();
		return RunAsync("gunsmith.attachments", model, 0L, null, null, (string _) => new Dictionary<string, object>
		{
			["model"] = model,
			["files"] = fileList?.ToArray()
		}, (JsonElement r, WorldShadowRecord rec) =>
		{
			List<string> list = new List<string>();
			List<string> list2 = ((r.TryGetProperty("models", out var value) && value.ValueKind == JsonValueKind.Array) ? (from x in value.EnumerateArray()
				select x.GetString()).ToList() : new List<string>());
			if (!mine.SequenceEqual(list2, StringComparer.OrdinalIgnoreCase))
			{
				list.Add($"models C# [{string.Join(",", mine)}], ядро [{string.Join(",", list2)}]");
			}
			if (fileList != null)
			{
				List<string> list3 = ((r.TryGetProperty("files", out var value2) && value2.ValueKind == JsonValueKind.Array) ? (from x in value2.EnumerateArray()
					select (!x.TryGetProperty("model", out var value3) || value3.ValueKind != JsonValueKind.String) ? null : value3.GetString()).ToList() : new List<string>());
				for (int num = 0; num < fileList.Count; num++)
				{
					if (!string.Equals(mineOf[num], (num < list3.Count) ? list3[num] : "<нет>", StringComparison.OrdinalIgnoreCase))
					{
						list.Add($"{fileList[num]}: C# {mineOf[num] ?? "-"}, ядро {((num < list3.Count) ? (list3[num] ?? "-") : "<нет>")}");
					}
				}
			}
			rec.Mg = $"обвесов {mine.Count}" + ((fileList == null) ? "" : $", файлов {fileList.Count}");
			return list;
		});
	}

	public static void Extrude(byte[] bgra, int w, int h, float widthM, float depthM, ExtrudeService.Mesh? mg, string? mgError, long mgMs)
	{
		try
		{
			if (Off("gunsmith.extrude"))
			{
				return;
			}
			byte[] input = bgra.ToArray();
			byte[] mine = ((mg == null) ? null : Mgex(mg));
			int verts = mg?.Positions.Count ?? 0;
			int idx = mg?.Indices.Count ?? 0;
			RunAsync("gunsmith.extrude", $"{w}x{h} {widthM:0.###}x{depthM:0.###} м", mgMs, mgError, null, (string dir) =>
			{
				string text = Path.Combine(dir, "in.bgra");
				File.WriteAllBytes(text, input);
				return new Dictionary<string, object>
				{
					["bgra"] = text,
					["width"] = w,
					["height"] = h,
					["width_m"] = widthM,
					["depth_m"] = depthM,
					["out"] = Path.Combine(dir, "mesh.mgex")
				};
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				bool flag = r.TryGetProperty("mesh", out var value) && value.ValueKind == JsonValueKind.True;
				rec.Mg = ((mine == null) ? "без сетки" : $"вершин {verts}, индексов {idx}");
				rec.Core = (flag ? $"вершин {Num(r, "vertices")}, индексов {Num(r, "indices")}" : "без сетки");
				if (flag != (mine != null))
				{
					list.Add("сетка: C# " + ((mine == null) ? "нет" : "есть") + ", ядро " + (flag ? "есть" : "нет"));
					return list;
				}
				if (mine == null)
				{
					return list;
				}
				byte[] array = File.ReadAllBytes(Str(r, "out"));
				if (!array.AsSpan().SequenceEqual(mine))
				{
					int i;
					for (i = 0; i < Math.Min(array.Length, mine.Length) && array[i] == mine[i]; i++)
					{
					}
					list.Add($"MGEX: {mine.Length}/{array.Length} байт, первое отличие на {i}");
				}
				return list;
			});
		}
		catch
		{
		}
	}

	internal static byte[] Mgex(ExtrudeService.Mesh m)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		binaryWriter.Write("MGEX"u8);
		binaryWriter.Write(1u);
		binaryWriter.Write((uint)m.Positions.Count);
		binaryWriter.Write((uint)m.Indices.Count);
		for (int i = 0; i < m.Positions.Count; i++)
		{
			Vector3 vector = m.Positions[i];
			Vector3 vector2 = m.Normals[i];
			Vector2 vector3 = m.UVs[i];
			binaryWriter.Write(vector.X);
			binaryWriter.Write(vector.Y);
			binaryWriter.Write(vector.Z);
			binaryWriter.Write(vector2.X);
			binaryWriter.Write(vector2.Y);
			binaryWriter.Write(vector2.Z);
			binaryWriter.Write(vector3.X);
			binaryWriter.Write(vector3.Y);
		}
		foreach (ushort index in m.Indices)
		{
			binaryWriter.Write(index);
		}
		binaryWriter.Flush();
		return memoryStream.ToArray();
	}

	public static ShrinkTap? BeginShrinkPass(long target = 100663296L)
	{
		try
		{
			if (Off("gunsmith.shrink_rpf"))
			{
				return null;
			}
			return _shrinkTap = new ShrinkTap
			{
				Prev = _shrinkTap,
				Target = target
			};
		}
		catch
		{
			return null;
		}
	}

	public static void NoteShrinkSource(string name)
	{
		ShrinkTap shrinkTap = _shrinkTap;
		if (shrinkTap != null)
		{
			shrinkTap.SourceName = name;
		}
	}

	public static void NoteCopied(string name)
	{
		_shrinkTap?.Copied.Add(Leaf(name));
	}

	public static void NoteShrink(string name, long before, byte[]? shrunk)
	{
		ShrinkTap shrinkTap = _shrinkTap;
		if (shrinkTap == null)
		{
			return;
		}
		try
		{
			long item = ((shrunk == null) ? before : OversizedResourceShrinker.PayloadSizeFromHeader(shrunk));
			shrinkTap.Items[Leaf(name)] = (shrunk != null, before, item);
		}
		catch
		{
		}
	}

	public static void EndShrinkPass(ShrinkTap? t, byte[] source, string? mgError)
	{
		if (t == null)
		{
			return;
		}
		try
		{
			_shrinkTap = t.Prev;
			if (t.Items.Count == 0 || source == null || source.Length == 0)
			{
				return;
			}
			long elapsedMilliseconds = t.Sw.ElapsedMilliseconds;
			Dictionary<string, (bool Changed, long Before, long After)> items = t.Items.ToDictionary((KeyValuePair<string, (bool Changed, long Before, long After)> p) => p.Key, (KeyValuePair<string, (bool Changed, long Before, long After)> p) => p.Value, StringComparer.OrdinalIgnoreCase);
			HashSet<string> copied = t.Copied.ToHashSet(StringComparer.OrdinalIgnoreCase);
			string name = t.SourceName;
			long target = t.Target;
			RunAsync("gunsmith.shrink_rpf", $"{name} heavy={items.Count}", elapsedMilliseconds, mgError, null, (string dir) =>
			{
				string text = Path.Combine(dir, "src", name);
				Directory.CreateDirectory(Path.GetDirectoryName(text));
				File.WriteAllBytes(text, source);
				return new Dictionary<string, object>
				{
					["rpf"] = text,
					["out"] = Path.Combine(dir, "out.rpf"),
					["name"] = name,
					["keys"] = KeysDir(),
					["batch"] = true,
					["target"] = target
				};
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				Dictionary<string, (bool Changed, long After, bool Unsupported)> core = CoreShrunk(r, "items");
				int num = 0;
				foreach (var (text2, tuple2) in core)
				{
					if (!items.TryGetValue(text2, out (bool, long, long) value))
					{
						if (copied.Contains(text2))
						{
							list.Add(text2 + ": тяжёлый у ядра, C# не ужимал");
						}
						else
						{
							num++;
						}
					}
					else
					{
						string text3 = ShrinkDecision(value.Item1, value.Item3, target);
						string text4 = ShrinkDecision(tuple2.Item1, tuple2.Item2, target);
						if (text3 != text4)
						{
							list.Add($"{text2}: C# {text3} {Mb(value.Item3)}, ядро {text4} {Mb(tuple2.Item2)}" + (tuple2.Item3 ? " (unsupported)" : ""));
						}
					}
				}
				foreach (string item in items.Keys.Where((string n) => !core.ContainsKey(n)))
				{
					list.Add(item + ": тяжёлый у C#, ядро не трогало");
				}
				rec.Mg = $"тяжёлых {items.Count}, ужато {Enumerable.Count(items, (KeyValuePair<string, (bool Changed, long Before, long After)> i) => i.Value.Changed)}";
				rec.Core = $"тяжёлых {core.Count}, ужато {Enumerable.Count(core, (KeyValuePair<string, (bool Changed, long After, bool Unsupported)> i) => i.Value.Changed)}, unsupported {Enumerable.Count(core, (KeyValuePair<string, (bool Changed, long After, bool Unsupported)> i) => i.Value.Unsupported)}";
				rec.Note = ((num > 0) ? $"не скопированы C# (сняты или заменены): {num}" : null);
				return list;
			});
		}
		catch
		{
		}
	}

	public static PrepareTicket? BeginPrepare(string where, IReadOnlyDictionary<string, byte[]> files, bool shrink, float scale, IReadOnlyDictionary<string, float>? perGun, long target = 100663296L)
	{
		try
		{
			if (Off("gunsmith.prepare"))
			{
				return null;
			}
			PrepareTicket prepareTicket = new PrepareTicket
			{
				Where = where,
				Shrink = shrink,
				Scale = scale,
				Target = target
			};
			if (perGun != null)
			{
				foreach (var (key, value) in perGun)
				{
					prepareTicket.PerGun[key] = value;
				}
			}
			prepareTicket.Inputs = files.Where((KeyValuePair<string, byte[]> kv) =>
			{
				byte[] value2 = kv.Value;
				return value2 != null && value2.Length > 0 && Path.GetFileName(kv.Key) == kv.Key && (OversizedResourceShrinker.IsShrinkable(kv.Key) || kv.Key.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase));
			}).ToList();
			return prepareTicket;
		}
		catch
		{
			return null;
		}
	}

	public static void NotePrepareShrink(PrepareTicket? t, string name, OversizedResourceShrinker.Outcome r)
	{
		if (t == null)
		{
			return;
		}
		try
		{
			lock (t.Shrunk)
			{
				t.Shrunk[name] = (r.Changed, r.BeforeBytes, r.AfterBytes);
			}
		}
		catch
		{
		}
	}

	public static void NotePrepareScale(PrepareTicket? t, string name, bool changed)
	{
		if (t == null)
		{
			return;
		}
		try
		{
			lock (t.Scaled)
			{
				t.Scaled[name] = changed;
			}
		}
		catch
		{
		}
	}

	public static void EndPrepare(PrepareTicket? t, IReadOnlyDictionary<string, byte[]> files, string? mgError)
	{
		if (t == null)
		{
			return;
		}
		try
		{
			long elapsedMilliseconds = t.Sw.ElapsedMilliseconds;
			string name = $"{t.Where} files={t.Inputs.Count}" + (t.Shrink ? " shrink" : "") + (((double)Math.Abs(t.Scale - 1f) > 1E-06 || t.PerGun.Count > 0) ? $" scale={t.Scale:0.##}/{t.PerGun.Count}" : "");
			long num = ((IEnumerable<KeyValuePair<string, byte[]>>)t.Inputs).Sum((Func<KeyValuePair<string, byte[]>, long>)((KeyValuePair<string, byte[]> i) => i.Value.Length));
			bool flag;
			lock (t.Shrunk)
			{
				lock (t.Scaled)
				{
					flag = t.Shrunk.Count == 0 && t.Scaled.Count == 0;
				}
			}
			if ((t.Inputs.Count == 0) | flag)
			{
				return;
			}
			if (num > MaxPrepareBytes)
			{
				Write(new WorldShadowRecord
				{
					Area = "gunsmith",
					Op = "gunsmith.prepare",
					Name = name,
					Result = "skipped",
					Key = "gunsmith.prepare_too_big",
					Detail = Mb(num) + " > " + Mb(MaxPrepareBytes),
					MgMs = elapsedMilliseconds
				});
				return;
			}
			List<KeyValuePair<string, byte[]>> inputs = t.Inputs;
			Dictionary<string, byte[]> final = inputs.ToDictionary((KeyValuePair<string, byte[]> i) => i.Key, (KeyValuePair<string, byte[]> i) => (!files.TryGetValue(i.Key, out byte[] value)) ? null : value, StringComparer.OrdinalIgnoreCase);
			Dictionary<string, (bool Changed, long Before, long After)> shrunk;
			lock (t.Shrunk)
			{
				shrunk = new Dictionary<string, (bool, long, long)>(t.Shrunk, StringComparer.OrdinalIgnoreCase);
			}
			Dictionary<string, bool> scaled;
			lock (t.Scaled)
			{
				scaled = new Dictionary<string, bool>(t.Scaled, StringComparer.OrdinalIgnoreCase);
			}
			bool shrink = t.Shrink;
			float scale = t.Scale;
			Dictionary<string, float> perGun = t.PerGun;
			long target = t.Target;
			RunAsync("gunsmith.prepare", name, elapsedMilliseconds, mgError, null, (string dir) =>
			{
				string inDir = Path.Combine(dir, "in");
				Directory.CreateDirectory(inDir);
				return new Dictionary<string, object>
				{
					["files"] = ((IEnumerable<KeyValuePair<string, byte[]>>)inputs).Select((Func<KeyValuePair<string, byte[]>, object>)((KeyValuePair<string, byte[]> i) =>
					{
						string text = Path.Combine(inDir, i.Key);
						File.WriteAllBytes(text, i.Value);
						return new Dictionary<string, object>
						{
							["name"] = i.Key,
							["file"] = text
						};
					})).ToArray(),
					["out_dir"] = Path.Combine(dir, "out"),
					["shrink"] = shrink,
					["scale"] = scale,
					["per_gun"] = ((IEnumerable<KeyValuePair<string, float>>)perGun).ToDictionary((Func<KeyValuePair<string, float>, string>)((KeyValuePair<string, float> p) => p.Key), (Func<KeyValuePair<string, float>, object>)((KeyValuePair<string, float> p) => p.Value)),
					["target"] = target
				};
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				List<string> list = new List<string>();
				Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				if (r.TryGetProperty("written", out var value) && value.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item in value.EnumerateArray())
					{
						dictionary[Str(item, "name") ?? ""] = Str(item, "file") ?? "";
					}
				}
				HashSet<string> hashSet = (from i in inputs.Where((KeyValuePair<string, byte[]> i) =>
					{
						byte[] array = final[i.Key];
						return array != null && array != i.Value;
					})
					select i.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
				foreach (string item2 in hashSet.Union(dictionary.Keys, StringComparer.OrdinalIgnoreCase))
				{
					if (!hashSet.Contains(item2) || !dictionary.ContainsKey(item2))
					{
						list.Add(item2 + ": меняет только " + (hashSet.Contains(item2) ? "C#" : "ядро"));
					}
				}
				Dictionary<string, (bool, long, bool)> dictionary2 = CoreShrunk(r, "shrunk");
				foreach (string item3 in shrunk.Keys.Union(dictionary2.Keys, StringComparer.OrdinalIgnoreCase))
				{
					bool flag2 = shrunk.TryGetValue(item3, out (bool, long, long) value2);
					bool flag3 = dictionary2.TryGetValue(item3, out var value3);
					if (!flag2 || !flag3)
					{
						list.Add(item3 + ": ужимало только " + (flag2 ? "C#" : "ядро"));
					}
					else
					{
						string text = ShrinkDecision(value2.Item1, value2.Item3, target);
						string text2 = ShrinkDecision(value3.Item1, value3.Item2, target);
						if (text != text2)
						{
							list.Add($"{item3}: C# {text} {Mb(value2.Item3)}, ядро {text2} {Mb(value3.Item2)}" + (value3.Item3 ? " (unsupported)" : ""));
						}
					}
				}
				Dictionary<string, (bool, string)> dictionary3 = new Dictionary<string, (bool, string)>(StringComparer.OrdinalIgnoreCase);
				if (r.TryGetProperty("scaled", out var value4) && value4.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item4 in value4.EnumerateArray())
					{
						dictionary3[Str(item4, "name") ?? ""] = (item4.TryGetProperty("changed", out var value5) && value5.ValueKind == JsonValueKind.True, Str(item4, "error") ?? Str(item4, "note"));
					}
				}
				foreach (string item5 in scaled.Keys.Union(dictionary3.Keys, StringComparer.OrdinalIgnoreCase))
				{
					bool flag4 = scaled.TryGetValue(item5, out var value6);
					bool flag5 = dictionary3.TryGetValue(item5, out var value7);
					if (!flag4 || !flag5)
					{
						list.Add(item5 + ": масштаб только " + (flag4 ? "C#" : "ядро"));
					}
					else if (value6 != value7.Item1)
					{
						list.Add($"{item5}: уменьшена C# {(value6 ? "да" : "нет")}, ядро {(value7.Item1 ? "да" : "нет")}" + ((value7.Item2 == null) ? "" : (" (" + value7.Item2 + ")")));
					}
				}
				rec.Mg = $"изменено {hashSet.Count}, ужато {Enumerable.Count(shrunk, (KeyValuePair<string, (bool Changed, long Before, long After)> s) => s.Value.Changed)} из {shrunk.Count}, уменьшено {Enumerable.Count(scaled, (KeyValuePair<string, bool> s) => s.Value)} из {scaled.Count}";
				rec.Core = $"изменено {dictionary.Count}, ужато {Enumerable.Count(dictionary2, (KeyValuePair<string, (bool Changed, long After, bool Unsupported)> s) => s.Value.Changed)} из {dictionary2.Count}, уменьшено {Enumerable.Count(dictionary3, (KeyValuePair<string, (bool Changed, string Why)> s) => s.Value.Changed)} из {dictionary3.Count}";
				rec.Note = "содержимое: ужатых - res.shrink, уменьшенных - model.scale (поштучные тени)";
				return list;
			});
		}
		catch
		{
		}
	}

	private static Dictionary<string, (bool Changed, long After, bool Unsupported)> CoreShrunk(JsonElement r, string key)
	{
		Dictionary<string, (bool, long, bool)> dictionary = new Dictionary<string, (bool, long, bool)>(StringComparer.OrdinalIgnoreCase);
		if (r.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				dictionary[Leaf(Str(item, "name") ?? "")] = (item.TryGetProperty("changed", out var value2) && value2.ValueKind == JsonValueKind.True, Num(item, "after"), item.TryGetProperty("unsupported", out var value3) && value3.ValueKind == JsonValueKind.True);
			}
		}
		return dictionary;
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

	private static string Leaf(string n)
	{
		return n.Replace('\\', '/').Split('/')[^1];
	}

	private static string Mb(long b)
	{
		if (b >= 0)
		{
			return $"{(double)b / 1048576.0:0.#} МБ";
		}
		return "?";
	}

	public static void Reconcile(string dlc, bool installed, string mgVerdict, bool? mgInside, long mgMs)
	{
		try
		{
			if (Off("gunsmith.reconcile"))
			{
				return;
			}
			(long, DateTime) before = Stamp(dlc);
			RunAsync("gunsmith.reconcile", $"installed={installed}", mgMs, null, MetaLimit, (string _) => new Dictionary<string, object>
			{
				["dlc"] = dlc,
				["installed"] = installed,
				["keys"] = KeysDir()
			}, (JsonElement r, WorldShadowRecord rec) =>
			{
				(long, DateTime) tuple = Stamp(dlc);
				(long, DateTime) tuple2 = before;
				if (tuple.Item1 != tuple2.Item1 || tuple.Item2 != tuple2.Item2)
				{
					rec.Result = "skipped";
					rec.Key = "gunsmith.reconcile_raced";
					rec.Detail = "C# записал DLC, пока ядро читало";
					return (List<string>?)null;
				}
				List<string> list = new List<string>();
				string text = Str(r, "verdict");
				bool flag = r.TryGetProperty("inside", out var value);
				if (flag)
				{
					JsonValueKind valueKind = value.ValueKind;
					bool flag2 = valueKind - 5 <= JsonValueKind.Object;
					flag = flag2;
				}
				bool? flag3 = (flag ? new bool?(value.GetBoolean()) : ((bool?)null));
				bool flag4 = r.TryGetProperty("dlc_exists", out var value2) && value2.ValueKind == JsonValueKind.True;
				if (text != mgVerdict)
				{
					string[] array = new string[5] { "решение C# ", mgVerdict, ", ядро ", text, null };
					string text2 = Str(r, "reason");
					array[4] = ((text2 != null) ? (" (" + text2 + ")") : "");
					list.Add(string.Concat(array));
				}
				if (flag4 && mgInside != flag3)
				{
					list.Add("miami_weapon.rpf внутри: C# " + Tri(mgInside) + ", ядро " + Tri(flag3));
				}
				rec.Mg = mgVerdict + ", внутри " + Tri(mgInside);
				rec.Core = $"{text}, внутри {Tri(flag3)}, DLC {(flag4 ? "есть" : "нет")}";
				return list;
			});
		}
		catch
		{
		}
	}

	private static string Tri(bool? b)
	{
		if (b.HasValue)
		{
			if (!b.Value)
			{
				return "нет";
			}
			return "да";
		}
		return "?";
	}

	private static (long, DateTime) Stamp(string path)
	{
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			return fileInfo.Exists ? (fileInfo.Length, fileInfo.LastWriteTimeUtc) : (-1L, default);
		}
		catch
		{
			return (-2L, default);
		}
	}

	private static Task RunAsync(string op, string name, long mgMs, string? mgError, TimeSpan? limit, Func<string, Dictionary<string, object?>> args, Func<JsonElement, WorldShadowRecord, List<string>?> compare)
	{
		Task task = Task.Run(async () =>
		{
			WorldShadowRecord rec = new WorldShadowRecord
			{
				Area = "gunsmith",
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
					Trip(rec.Key, mgCoreLoadResult.Message);
				}
				else
				{
					rec.CoreVersion = CoreReduxDll.BuildOf(core);
					Directory.CreateDirectory(dir);
					Dictionary<string, object> args2 = args(dir);
					using CancellationTokenSource cts = new CancellationTokenSource(limit ?? Timeout);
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
						rec.Key = "gunsmith.shadow_late";
						rec.Detail = $"тень не успела за {(limit ?? Timeout).TotalSeconds:0} с";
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
			}
			catch (Exception ex2)
			{
				rec.Result = "error";
				rec.Key = "gunsmith.exception";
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
			return -1L;
		}
		return value.GetInt64();
	}

	private static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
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
				Console.WriteLine("[MgCore] gunsmith: тень мастерской оружия выключена до конца запуска: " + key + (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")")));
			}
			catch
			{
			}
		}
	}

	private static void Write(WorldShadowRecord rec)
	{
		CoreShadowJournal.Gunsmith.Write(rec.ToLogLine(), rec.ToJson());
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null)
	{
		lock (Gate)
		{
			_tripped = null;
			SeenAttach.Clear();
		}
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		MetaLimit = TimeSpan.FromSeconds(30.0);
		Timeout = TimeSpan.FromMinutes(2.0);
	}
}
