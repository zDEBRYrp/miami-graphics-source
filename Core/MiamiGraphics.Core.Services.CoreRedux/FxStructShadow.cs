using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.Fx;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class FxStructShadow
{
	internal const int MaxPending = 8;

	private static readonly SemaphoreSlim Slots = new SemaphoreSlim(1);

	private static readonly object Gate = new object();

	private static readonly List<Task> Running = new List<Task>();

	private static string? _tripped;

	private static int _pending;

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_fx_struct_shadow");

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
			if (FxStructShadowSwitch.DisabledReason() == null)
			{
				return TrippedBy != null;
			}
			return true;
		}
	}

	public static void Slot(string where, byte[] baseCore, byte[]? donor, IReadOnlyList<FxSlot> slots, byte[]? mgCore, FxSlotReport? rep, string? mgError, long mgMs)
	{
		try
		{
			if (Off)
			{
				return;
			}
			byte[] input = baseCore.ToArray();
			byte[] donorCopy = donor?.ToArray();
			List<Dictionary<string, object>> slotArgs = slots.Select((FxSlot s) => SlotArg(s)).ToList();
			byte[] mg = mgCore?.ToArray();
			Dictionary<string, object> report = ((rep == null) ? null : new Dictionary<string, object>
			{
				["unchanged"] = rep.Unchanged,
				["slots"] = rep.Slots,
				["donor_from_base"] = rep.DonorFromBase,
				["base_tracer_stubbed"] = rep.BaseTracerStubbed
			});
			Launch("fx.slot_core", where, mgMs, mgError, (string dir) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["struct"] = true,
					["core"] = Put(dir, "core.ypt", input),
					["slots"] = slotArgs,
					["out_core"] = Path.Combine(dir, "out.ypt")
				};
				if (donorCopy != null)
				{
					dictionary["donor_core"] = Put(dir, "donor.ypt", donorCopy);
				}
				return dictionary;
			}, (JsonElement r, WorldShadowRecord rec, string dir) =>
			{
				List<string> list = new List<string>();
				if (report != null)
				{
					foreach (var (k, want) in report)
					{
						Same(r, k, want, list);
					}
				}
				rec.Mg = ((report == null) ? null : string.Join(" ", report.Select((KeyValuePair<string, object> kv) => kv.Key + "=" + Fmt(kv.Value))));
				rec.Core = Summary(r, "unchanged", "slots", "donor_from_base", "base_tracer_stubbed", "overridden", "core_size");
				Content(mg, r, dir, list, input);
				return list;
			});
		}
		catch
		{
		}
	}

	public static void Hit(string where, byte[] baseCore, string? bloodBefore, FxHitTune? tune, string? planBlood, byte[]? mgCore, FxHitTuneReport? rep, string? mgError, long mgMs)
	{
		try
		{
			if (Off || tune == null || bloodBefore == null || !tune.CoreCompatible)
			{
				return;
			}
			byte[] input = baseCore.ToArray();
			byte[] mg = mgCore?.ToArray();
			List<string> built = rep?.Built.OrderBy((string x) => x, StringComparer.Ordinal).ToList();
			List<string> missing = rep?.Missing.OrderBy((string x) => x, StringComparer.Ordinal).ToList();
			Dictionary<string, string> greys = ((rep != null) ? rep.Greys.ToDictionary((KeyValuePair<string, string> kv) => kv.Key, (KeyValuePair<string, string> kv) => kv.Value, StringComparer.Ordinal) : null);
			Dictionary<string, object?> tuneArg = new Dictionary<string, object>
			{
				["body"] = HitLayer(tune.Body),
				["head_mode"] = tune.HeadMode
			};
			if (tune.Head != null)
			{
				tuneArg["head"] = HitLayer(tune.Head);
			}
			Launch("fx.hit_core", where, mgMs, mgError, (string dir) => new Dictionary<string, object>
			{
				["struct"] = true,
				["core"] = Put(dir, "core.ypt", input),
				["blood"] = Put(dir, "bloodfx.dat", Encoding.Latin1.GetBytes(bloodBefore)),
				["tune"] = tuneArg,
				["out_core"] = Path.Combine(dir, "out.ypt"),
				["out_blood"] = Path.Combine(dir, "out_bloodfx.dat")
			}, (JsonElement r, WorldShadowRecord rec, string dir) =>
			{
				List<string> list = new List<string>();
				if (built != null)
				{
					SameList(r, "built", built, list);
				}
				if (missing != null)
				{
					SameList(r, "missing", missing, list);
				}
				if (greys != null)
				{
					SameNamed(r, "greys", greys, list);
				}
				string path = Path.Combine(dir, "out_bloodfx.dat");
				if (planBlood != null && File.Exists(path))
				{
					string text = Encoding.Latin1.GetString(File.ReadAllBytes(path));
					if (Lines(text) != Lines(planBlood))
					{
						list.Add("bloodfx.dat ядра не совпал с планом C#: " + FirstLineDiff(planBlood, text));
					}
				}
				rec.Mg = $"built={built?.Count} missing={missing?.Count} greys={greys?.Count}";
				rec.Core = Summary(r, "unchanged", "rerouted", "core_size") + $" built={Len(r, "built")} greys={Len(r, "greys")}";
				Content(mg, r, dir, list, input);
				return list;
			});
		}
		catch
		{
		}
	}

	public static void Fire(string where, byte[] baseCore, IReadOnlyList<FxFireOrder> orders, IReadOnlyDictionary<string, byte[]>? donors, string? explosionFx, byte[]? mgCore, FxFireReport? rep, string? mgError, long mgMs)
	{
		try
		{
			if (Off || orders.Count == 0)
			{
				return;
			}
			byte[] input = baseCore.ToArray();
			byte[] mg = mgCore?.ToArray();
			SortedDictionary<string, object?> targets = new SortedDictionary<string, object>(StringComparer.Ordinal);
			foreach (FxFireOrder order in orders)
			{
				if (!targets.ContainsKey(order.Target))
				{
					targets[order.Target] = FireLook(order.Look, order.DonorKey);
				}
			}
			List<string> keys = (from o in orders
				select o.DonorKey into k
				where k != null
				select k).Distinct().ToList();
			Dictionary<string, byte[]> donorCopy = ((donors != null) ? donors.Where((KeyValuePair<string, byte[]> kv) => keys.Contains(kv.Key)).ToDictionary((KeyValuePair<string, byte[]> kv) => kv.Key, (KeyValuePair<string, byte[]> kv) => kv.Value.ToArray()) : null);
			List<string> built = rep?.Built.OrderBy((string x) => x, StringComparer.Ordinal).ToList();
			List<string> missing = rep?.Missing.OrderBy((string x) => x, StringComparer.Ordinal).ToList();
			Dictionary<string, string> greys = ((rep != null) ? rep.Greys.ToDictionary((KeyValuePair<string, string> kv) => kv.Key, (KeyValuePair<string, string> kv) => kv.Value, StringComparer.Ordinal) : null);
			Dictionary<string, string> donorTex = ((rep != null) ? rep.DonorTextures.ToDictionary((KeyValuePair<string, string> kv) => kv.Key, (KeyValuePair<string, string> kv) => kv.Value, StringComparer.Ordinal) : null);
			Launch("fx.fire_core", where, mgMs, mgError, (string dir) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["struct"] = true,
					["core"] = Put(dir, "core.ypt", input),
					["targets"] = targets,
					["out_core"] = Path.Combine(dir, "out.ypt")
				};
				if (explosionFx != null)
				{
					dictionary["explosion"] = Put(dir, "explosionfx.dat", Encoding.Latin1.GetBytes(explosionFx));
				}
				if (donorCopy != null && donorCopy.Count > 0)
				{
					dictionary["donor_cores"] = donorCopy.Select((KeyValuePair<string, byte[]> kv, int i) => (Key: kv.Key, Put(dir, $"donor{i}.ypt", kv.Value))).ToDictionary(((string Key, string) x) => x.Key, ((string Key, string) x) => x.Item2);
				}
				return dictionary;
			}, (JsonElement r, WorldShadowRecord rec, string dir) =>
			{
				List<string> list = new List<string>();
				if (built != null)
				{
					SameList(r, "built", built, list);
				}
				if (missing != null)
				{
					SameList(r, "missing", missing, list);
				}
				if (greys != null)
				{
					SameNamed(r, "greys", greys, list);
				}
				if (donorTex != null)
				{
					SameNamed(r, "donor_textures", donorTex, list);
				}
				rec.Mg = $"orders={orders.Count} built={built?.Count} missing={missing?.Count} greys={greys?.Count} donor_textures={donorTex?.Count}";
				rec.Core = Summary(r, "unchanged", "spawned", "core_size") + $" built={Len(r, "built")} greys={Len(r, "greys")} donor_textures={Len(r, "donor_textures")}";
				Content(mg, r, dir, list, input);
				return list;
			});
		}
		catch
		{
		}
	}

	public static void Lamp(string where, byte[] baseCore, FxLampFxPart? part, byte[]? image, byte[]? mgCore, FxLampFxReport? rep, string? mgError, long mgMs)
	{
		try
		{
			if (Off || part == null)
			{
				return;
			}
			byte[] input = baseCore.ToArray();
			byte[] img = image?.ToArray();
			byte[] mg = mgCore?.ToArray();
			Dictionary<string, object?> partArg = new Dictionary<string, object>
			{
				["sprite"] = part.Sprite,
				["motion"] = part.Motion,
				["colour"] = part.Colour,
				["count"] = part.Count,
				["size"] = part.Size
			};
			(bool Built, string? Missing)? want = ((rep == null) ? (((bool, string)?)null) : new (bool, string)?((rep.Built, rep.Missing)));
			Launch("fx.lamp_core", where, mgMs, mgError, (string dir) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["struct"] = true,
					["core"] = Put(dir, "core.ypt", input),
					["part"] = partArg,
					["out_core"] = Path.Combine(dir, "out.ypt")
				};
				if (img != null)
				{
					dictionary["image"] = Put(dir, "lamp.png", img);
				}
				return dictionary;
			}, (JsonElement r, WorldShadowRecord rec, string dir) =>
			{
				List<string> list = new List<string>();
				if (want.HasValue)
				{
					(bool, string) valueOrDefault = want.GetValueOrDefault();
					Same(r, "built", valueOrDefault.Item1, list);
					string text = ((r.TryGetProperty("missing", out var value) && value.ValueKind == JsonValueKind.String) ? value.GetString() : null);
					if (!string.Equals(text, valueOrDefault.Item2, StringComparison.Ordinal))
					{
						list.Add("missing C# " + (valueOrDefault.Item2 ?? "-") + ", ядро " + (text ?? "-"));
					}
				}
				rec.Mg = ((!want.HasValue) ? null : $"built={want.Value.Built} missing={want.Value.Missing ?? "-"}");
				rec.Core = Summary(r, "unchanged", "built", "missing", "core_size");
				Content(mg, r, dir, list, input);
				return list;
			});
		}
		catch
		{
		}
	}

	public static bool TrySlotPrimary(string where, byte[] baseCore, byte[]? donor, IReadOnlyList<FxSlot> slots, out byte[]? res, out FxSlotReport? rep)
	{
		res = null;
		rep = null;
		if (!CorePrimary.On("fx_slot"))
		{
			return false;
		}
		List<Dictionary<string, object>> slotArgs = slots.Select((FxSlot s) => SlotArg(s)).ToList();
		if (!Primary("fx_slot", "fx.slot_core", baseCore, (string dir) =>
		{
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["struct"] = true,
				["core"] = Put(dir, "core.ypt", baseCore),
				["slots"] = slotArgs,
				["out_core"] = Path.Combine(dir, "out.ypt")
			};
			if (donor != null)
			{
				dictionary["donor_core"] = Put(dir, "donor.ypt", donor);
			}
			return dictionary;
		}, out byte[] outCore, out JsonElement result))
		{
			return false;
		}
		rep = new FxSlotReport
		{
			Unchanged = Bool(result, "unchanged"),
			Slots = Int(result, "slots"),
			Stripped = Int(result, "stripped"),
			DonorFromBase = Bool(result, "donor_from_base"),
			BaseTracerStubbed = Bool(result, "base_tracer_stubbed"),
			ResultSha = Convert.ToHexString(SHA256.HashData(outCore))
		};
		rep.Notes.Add("ядро (основной путь fx_slot)");
		res = outCore;
		return true;
	}

	public static bool TryHitPrimary(string where, byte[] baseCore, string? bloodBefore, FxHitTune? tune, out byte[]? res, out FxHitTuneReport? rep)
	{
		res = null;
		rep = null;
		if (tune == null || bloodBefore == null || !CorePrimary.On("fx_hit"))
		{
			return false;
		}
		if (!tune.CoreCompatible)
		{
			return false;
		}
		Dictionary<string, object?> tuneArg = new Dictionary<string, object>
		{
			["body"] = HitLayer(tune.Body),
			["head_mode"] = tune.HeadMode
		};
		if (tune.Head != null)
		{
			tuneArg["head"] = HitLayer(tune.Head);
		}
		if (!Primary("fx_hit", "fx.hit_core", baseCore, (string dir) => new Dictionary<string, object>
		{
			["struct"] = true,
			["core"] = Put(dir, "core.ypt", baseCore),
			["blood"] = Put(dir, "bloodfx.dat", Encoding.Latin1.GetBytes(bloodBefore)),
			["tune"] = tuneArg,
			["out_core"] = Path.Combine(dir, "out.ypt"),
			["out_blood"] = Path.Combine(dir, "out_bloodfx.dat")
		}, out byte[] outCore, out JsonElement result))
		{
			return false;
		}
		FxHitTuneReport fxHitTuneReport = new FxHitTuneReport
		{
			Unchanged = Bool(result, "unchanged"),
			Stripped = Int(result, "stripped")
		};
		fxHitTuneReport.Built.AddRange(Names(result, "built"));
		fxHitTuneReport.Missing.AddRange(Names(result, "missing"));
		foreach (var (key, value) in Named(result, "greys"))
		{
			fxHitTuneReport.Greys[key] = value;
		}
		byte[] array = outCore;
		FxHitTuneReport fxHitTuneReport2 = fxHitTuneReport;
		res = array;
		rep = fxHitTuneReport2;
		return true;
	}

	public static bool TryFirePrimary(string where, byte[] baseCore, IReadOnlyList<FxFireOrder> orders, IReadOnlyDictionary<string, byte[]>? donors, string? explosionFx, out byte[]? res, out FxFireReport? rep)
	{
		res = null;
		rep = null;
		if (orders.Count == 0 || !CorePrimary.On("fx_fire"))
		{
			return false;
		}
		SortedDictionary<string, object?> targets = new SortedDictionary<string, object>(StringComparer.Ordinal);
		foreach (FxFireOrder order in orders)
		{
			if (!targets.ContainsKey(order.Target))
			{
				targets[order.Target] = FireLook(order.Look, order.DonorKey);
			}
		}
		List<string> keys = (from o in orders
			select o.DonorKey into k
			where k != null
			select k).Distinct().ToList();
		if (!Primary("fx_fire", "fx.fire_core", baseCore, (string dir) =>
		{
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["struct"] = true,
				["core"] = Put(dir, "core.ypt", baseCore),
				["targets"] = targets,
				["out_core"] = Path.Combine(dir, "out.ypt")
			};
			if (explosionFx != null)
			{
				dictionary["explosion"] = Put(dir, "explosionfx.dat", Encoding.Latin1.GetBytes(explosionFx));
			}
			IReadOnlyDictionary<string, byte[]>? readOnlyDictionary = donors;
			List<KeyValuePair<string, byte[]>> list = ((readOnlyDictionary != null) ? readOnlyDictionary.Where((KeyValuePair<string, byte[]> kv) => keys.Contains(kv.Key)).ToList() : null);
			if (list != null && list.Count > 0)
			{
				dictionary["donor_cores"] = list.Select((KeyValuePair<string, byte[]> kv, int i) => (Key: kv.Key, Put(dir, $"donor{i}.ypt", kv.Value))).ToDictionary(((string Key, string) x) => x.Key, ((string Key, string) x) => x.Item2);
			}
			return dictionary;
		}, out byte[] outCore, out JsonElement result))
		{
			return false;
		}
		FxFireReport fxFireReport = new FxFireReport
		{
			Unchanged = Bool(result, "unchanged"),
			Restored = Int(result, "restored")
		};
		fxFireReport.Built.AddRange(Names(result, "built"));
		fxFireReport.Missing.AddRange(Names(result, "missing"));
		foreach (var (key, value) in Named(result, "greys"))
		{
			fxFireReport.Greys[key] = value;
		}
		foreach (var (key2, value2) in Named(result, "donor_textures"))
		{
			fxFireReport.DonorTextures[key2] = value2;
		}
		byte[] array = outCore;
		FxFireReport fxFireReport2 = fxFireReport;
		res = array;
		rep = fxFireReport2;
		return true;
	}

	public static bool TryLampPrimary(string where, byte[] baseCore, FxLampFxPart? part, byte[]? image, out byte[]? res, out FxLampFxReport? rep)
	{
		res = null;
		rep = null;
		if (part == null || !CorePrimary.On("fx_lamp"))
		{
			return false;
		}
		Dictionary<string, object?> partArg = new Dictionary<string, object>
		{
			["sprite"] = part.Sprite,
			["motion"] = part.Motion,
			["colour"] = part.Colour,
			["count"] = part.Count,
			["size"] = part.Size
		};
		if (!Primary("fx_lamp", "fx.lamp_core", baseCore, (string dir) =>
		{
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["struct"] = true,
				["core"] = Put(dir, "core.ypt", baseCore),
				["part"] = partArg,
				["out_core"] = Path.Combine(dir, "out.ypt")
			};
			if (image != null)
			{
				dictionary["image"] = Put(dir, "lamp.png", image);
			}
			return dictionary;
		}, out byte[] outCore, out JsonElement result))
		{
			return false;
		}
		rep = new FxLampFxReport
		{
			Unchanged = Bool(result, "unchanged"),
			Built = Bool(result, "built"),
			Stripped = Int(result, "stripped"),
			Missing = ((result.TryGetProperty("missing", out var value) && value.ValueKind == JsonValueKind.String) ? value.GetString() : null)
		};
		res = outCore;
		return true;
	}

	private static bool Primary(string area, string op, byte[] input, Func<string, Dictionary<string, object?>> args, out byte[]? outCore, out JsonElement result)
	{
		outCore = null;
		result = default;
		Stopwatch stopwatch = Stopwatch.StartNew();
		string result2 = "error";
		string key = "fx.exception";
		string text = Path.Combine(Root, "primary_" + Guid.NewGuid().ToString("N").Substring(0, 12));
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				result2 = "unavailable";
				key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				return false;
			}
			Directory.CreateDirectory(text);
			Dictionary<string, object?> a = args(text);
			Task<MgCoreResult> task = Task.Run(() => core.RunAsync(op, a));
			if (!task.Wait(Timeout))
			{
				result2 = "refused";
				key = "fx.timeout";
				string left = text;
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
				text = "";
				return false;
			}
			MgCoreResult result3 = task.Result;
			if (!result3.Ok)
			{
				result2 = "refused";
				key = result3.Error?.Key ?? $"core.code_{result3.Code}";
				return false;
			}
			string path = Path.Combine(text, "out.ypt");
			ref byte[]? reference = ref outCore;
			object obj;
			if (File.Exists(path))
			{
				obj = File.ReadAllBytes(path);
			}
			else
			{
				obj = (Bool(result3.Result, "unchanged") ? input : null);
			}
			reference = (byte[]?)obj;
			if (outCore == null)
			{
				result2 = "refused";
				key = "fx.no_out";
				return false;
			}
			result = result3.Result.Clone();
			result2 = "core";
			key = null;
			return true;
		}
		catch (Exception)
		{
			result2 = "error";
			key = "fx.exception";
			outCore = null;
			return false;
		}
		finally
		{
			try
			{
				if (text.Length > 0 && Directory.Exists(text))
				{
					Directory.Delete(text, recursive: true);
				}
			}
			catch
			{
			}
			CorePrimary.Log(area, op, result2, key, stopwatch.ElapsedMilliseconds);
		}
	}

	private static bool Bool(JsonElement r, string k)
	{
		if (r.TryGetProperty(k, out var value))
		{
			return value.ValueKind == JsonValueKind.True;
		}
		return false;
	}

	private static int Int(JsonElement r, string k)
	{
		if (!r.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var value2))
		{
			return 0;
		}
		return value2;
	}

	private static IEnumerable<(string, string)> Named(JsonElement r, string k)
	{
		if (!r.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Array)
		{
			yield break;
		}
		foreach (JsonElement item in value.EnumerateArray())
		{
			if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("name", out var value2))
			{
				string text = value2.GetString();
				if (text != null)
				{
					JsonElement value3;
					yield return (text, item.TryGetProperty("source", out value3) ? (value3.GetString() ?? "") : "");
				}
			}
		}
	}

	internal static Dictionary<string, object?> SlotArg(FxSlot s)
	{
		FxLook look = s.Look;
		Dictionary<string, object> dictionary = new Dictionary<string, object>
		{
			["name"] = s.Name,
			["base"] = look.Base,
			["colour"] = look.Colour,
			["thickness"] = look.Thickness,
			["brightness"] = look.Brightness,
			["smoke"] = new Dictionary<string, object>
			{
				["mode"] = look.Smoke.Mode,
				["colour"] = look.Smoke.Colour
			}
		};
		double? length = look.Length;
		if (length.HasValue)
		{
			double valueOrDefault = length.GetValueOrDefault();
			dictionary["length"] = valueOrDefault;
		}
		string[] gradient = look.Gradient;
		if (gradient != null && gradient.Length > 0)
		{
			dictionary["gradient"] = gradient;
		}
		length = look.Alpha;
		if (length.HasValue)
		{
			double valueOrDefault2 = length.GetValueOrDefault();
			dictionary["alpha"] = valueOrDefault2;
		}
		length = look.Flicker;
		if (length.HasValue)
		{
			double valueOrDefault3 = length.GetValueOrDefault();
			dictionary["flicker"] = valueOrDefault3;
		}
		if (s.Overrides.Count > 0)
		{
			dictionary["overrides"] = s.Overrides.ToArray();
		}
		if (look.OwnHidden != null)
		{
			dictionary["own_hidden"] = true;
		}
		return dictionary;
	}

	private static Dictionary<string, object?> HitLayer(FxHitLayer l)
	{
		return new Dictionary<string, object>
		{
			["size"] = l.Size,
			["count"] = l.Count,
			["life"] = l.Life,
			["spread"] = l.Spread,
			["lift"] = l.Lift,
			["colour"] = l.Colour,
			["place"] = l.Place
		};
	}

	private static Dictionary<string, object?> FireLook(FxFireLook look, string? donorKey)
	{
		SortedDictionary<string, object> sortedDictionary = new SortedDictionary<string, object>(StringComparer.Ordinal);
		foreach (var (key, fxFireLayer2) in look.Layers)
		{
			sortedDictionary[key] = new Dictionary<string, object>
			{
				["size"] = fxFireLayer2.Size,
				["count"] = fxFireLayer2.Count,
				["life"] = fxFireLayer2.Life,
				["brightness"] = fxFireLayer2.Brightness,
				["colour"] = fxFireLayer2.Colour
			};
		}
		Dictionary<string, object> dictionary = new Dictionary<string, object>
		{
			["scale"] = look.Scale,
			["layers"] = sortedDictionary
		};
		if (donorKey != null)
		{
			dictionary["donor"] = donorKey;
		}
		return dictionary;
	}

	private static void Content(byte[]? mg, JsonElement r, string dir, List<string> diffs, byte[] input)
	{
		if (mg == null)
		{
			diffs.Add("ядро C# не получено");
			return;
		}
		bool flag = r.TryGetProperty("unchanged", out var value) && value.ValueKind == JsonValueKind.True;
		string path = Path.Combine(dir, "out.ypt");
		byte[] array;
		if (File.Exists(path))
		{
			array = File.ReadAllBytes(path);
		}
		else
		{
			array = (flag ? input : null);
		}
		if (array == null)
		{
			diffs.Add("ядро не записало out_core");
			return;
		}
		string text = CoreDiff(mg, array, dir);
		if (text != null)
		{
			diffs.Add(text);
		}
	}

	internal static string? CoreDiff(byte[] mg, byte[] core, string dir)
	{
		if (mg.AsSpan().SequenceEqual(core))
		{
			return null;
		}
		FxCoreDigest a = FxCoreDigest.Compute(FxYptXml.Export(mg, Path.Combine(dir, "x_mg"), "fx-shadow-mg", new TracerGraftService.Report()), Path.Combine(dir, "x_mg"), (string _) => false);
		FxCoreDigest b = FxCoreDigest.Compute(FxYptXml.Export(core, Path.Combine(dir, "x_core"), "fx-shadow-core", new TracerGraftService.Report()), Path.Combine(dir, "x_core"), (string _) => false);
		int num = Enumerable.Count(a.Entries, (KeyValuePair<string, string> kv) => b.Entries.TryGetValue(kv.Key, out string value) && value != kv.Value);
		int num2 = Enumerable.Count(a.Entries.Keys, (string k) => !b.Entries.ContainsKey(k));
		int num3 = Enumerable.Count(b.Entries.Keys, (string k) => !a.Entries.ContainsKey(k));
		if (num + num2 + num3 == 0)
		{
			return null;
		}
		return $"записей ядра C# {a.Count}, ядра {b.Count}: другое {num}, только C# {num2}, только ядро {num3} [" + string.Join(", ", FxCoreDigest.Diff(a, b)) + "]";
	}

	private static void Same(JsonElement r, string k, object want, List<string> diffs)
	{
		int value2;
		if (!r.TryGetProperty(k, out var value))
		{
			diffs.Add(k + ": в ответе ядра нет");
		}
		else if (!((want is bool flag) ? ((int)value.ValueKind == (flag ? 5 : 6)) : ((!(want is int num)) ? (value.ToString() == want.ToString()) : (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out value2) && value2 == num))))
		{
			diffs.Add($"{k}: C# {Fmt(want)}, ядро {value.GetRawText()}");
		}
	}

	private static List<string> Names(JsonElement r, string k)
	{
		List<string> list = new List<string>();
		if (!r.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return list;
		}
		foreach (JsonElement item2 in value.EnumerateArray())
		{
			List<string> list2 = list;
			string item;
			if (item2.ValueKind == JsonValueKind.String)
			{
				item = item2.GetString();
			}
			else
			{
				item = (item2.TryGetProperty("name", out var value2) ? value2.GetString() : item2.GetRawText());
			}
			list2.Add(item);
		}
		return list.OrderBy((string x) => x, StringComparer.Ordinal).ToList();
	}

	private static void SameList(JsonElement r, string k, List<string> want, List<string> diffs)
	{
		List<string> list = Names(r, k);
		if (!list.SequenceEqual(want, StringComparer.Ordinal))
		{
			diffs.Add($"{k}: только C# [{string.Join(", ", want.Except(list).Take(8))}], только ядро [{string.Join(", ", list.Except(want).Take(8))}]");
		}
	}

	private static void SameNamed(JsonElement r, string k, Dictionary<string, string> want, List<string> diffs)
	{
		SortedDictionary<string, string> sortedDictionary = new SortedDictionary<string, string>(StringComparer.Ordinal);
		if (r.TryGetProperty(k, out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("name", out var value2))
				{
					sortedDictionary[value2.GetString()] = (item.TryGetProperty("source", out var value3) ? (value3.GetString() ?? "") : "");
				}
			}
		}
		List<string> list = want.Select((KeyValuePair<string, string> kv) => kv.Key + "<-" + kv.Value).OrderBy((string x) => x, StringComparer.Ordinal).ToList();
		List<string> list2 = sortedDictionary.Select((KeyValuePair<string, string> kv) => kv.Key + "<-" + kv.Value).ToList();
		if (!list.SequenceEqual(list2, StringComparer.Ordinal))
		{
			diffs.Add($"{k}: только C# [{string.Join(", ", list.Except(list2).Take(6))}], только ядро [{string.Join(", ", list2.Except(list).Take(6))}]");
		}
	}

	private static string Lines(string s)
	{
		return string.Join("\n", from l in s.Replace("\r\n", "\n").Split('\n')
			select l.TrimEnd() into l
			where l.Length > 0
			select l);
	}

	private static string FirstLineDiff(string a, string b)
	{
		string[] array = Lines(a).Split('\n');
		string[] array2 = Lines(b).Split('\n');
		for (int i = 0; i < Math.Max(array.Length, array2.Length); i++)
		{
			string text = ((i < array.Length) ? array[i] : "<нет>");
			string text2 = ((i < array2.Length) ? array2[i] : "<нет>");
			if (text != text2)
			{
				return $"строка {i + 1}: C# «{Cut(text)}», ядро «{Cut(text2)}» (строк {array.Length} / {array2.Length})";
			}
		}
		return "";
	}

	private static string Cut(string s)
	{
		if (s.Length <= 80)
		{
			return s;
		}
		return s.Substring(0, 80) + "…";
	}

	private static int Len(JsonElement r, string k)
	{
		if (!r.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return -1;
		}
		return value.GetArrayLength();
	}

	private static string Summary(JsonElement r, params string[] keys)
	{
		return string.Join(" ", keys.Where((string k) => r.TryGetProperty(k, out var _)).Select((string k) =>
		{
			JsonElement property = r.GetProperty(k);
			string text = k;
			string? text2 = ((property.ValueKind == JsonValueKind.Array) ? property.GetArrayLength().ToString() : ((property.ValueKind == JsonValueKind.String) ? property.GetString() : property.GetRawText()));
			return text + "=" + text2;
		}));
	}

	private static string Fmt(object v)
	{
		if (!(v is bool))
		{
			if (v is double num)
			{
				return num.ToString("0.###", CultureInfo.InvariantCulture);
			}
			return v.ToString() ?? "";
		}
		return ((bool)v) ? "true" : "false";
	}

	private static void Launch(string op, string where, long mgMs, string? mgError, Func<string, Dictionary<string, object?>> args, Func<JsonElement, WorldShadowRecord, string, List<string>> compare)
	{
		if (Interlocked.Increment(ref _pending) > 8)
		{
			Interlocked.Decrement(ref _pending);
			Write(new WorldShadowRecord
			{
				Area = "fx",
				Op = op,
				Name = where,
				Result = "skipped",
				Key = "fx.shadow_busy",
				MgMs = mgMs
			});
			return;
		}
		Task task = Task.Run(async () =>
		{
			WorldShadowRecord rec = new WorldShadowRecord
			{
				Area = "fx",
				Op = op,
				Name = where,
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
					await Slots.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
					MgCoreResult mgCoreResult;
					try
					{
						Directory.CreateDirectory(dir);
						Dictionary<string, object> args2 = args(dir);
						using CancellationTokenSource cts = new CancellationTokenSource(Timeout);
						Stopwatch sw = Stopwatch.StartNew();
						try
						{
							mgCoreResult = await core.RunAsync(op, args2, null, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
						}
						catch (OperationCanceledException)
						{
							rec.CoreMs = sw.ElapsedMilliseconds;
							rec.Result = "timeout";
							rec.Key = "fx.timeout";
							return;
						}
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
						string key = rec.Key;
						if ((key == "fx.grow_no_room" || key == "fx.out_check") ? true : false)
						{
							rec.Note = "прежний путь C# (ожидаемый отказ)";
						}
						rec.Result = ((mgError != null) ? "both_refused" : "core_refused");
					}
					else if (mgError != null)
					{
						rec.Result = "mg_failed";
					}
					else
					{
						List<string> list = compare(mgCoreResult.Result, rec, dir);
						rec.Result = ((list.Count == 0) ? "equal" : "diff");
						if (list.Count > 0)
						{
							rec.Detail = string.Join("; ", list);
						}
					}
				}
			}
			catch (Exception ex2)
			{
				rec.Result = "error";
				rec.Key = "fx.exception";
				rec.Detail = ex2.GetType().Name + ": " + ex2.Message;
			}
			finally
			{
				Interlocked.Decrement(ref _pending);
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
				Console.WriteLine("[MgCore] fx: тень режима B выключена до конца запуска: " + key + (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")")));
			}
			catch
			{
			}
		}
	}

	private static void Write(WorldShadowRecord rec)
	{
		CoreShadowJournal.Fx.Write(rec.ToLogLine(), rec.ToJson());
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null)
	{
		lock (Gate)
		{
			_tripped = null;
		}
		Interlocked.Exchange(ref _pending, 0);
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromMinutes(5.0);
	}
}
