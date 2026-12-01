using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.Fx;
using MiamiGraphics.Core.Services.KillFx;
using MiamiGraphics.Core.Services.TracerPreview;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class FxHudPrimary
{
	public const string FxInstall = "fx_install";

	public const string FxKillFx = "fx_killfx";

	public const string FxPreview = "fx_preview";

	public const string HudReticle = "hud_reticle";

	public const string HudKillSign = "hud_kill_sign";

	public const string HudAmmo = "hud_ammo";

	public static readonly IReadOnlyList<string> Flags = new string[6] { "fx_install", "fx_killfx", "fx_preview", "hud_reticle", "hud_kill_sign", "hud_ammo" };

	internal const long MaxInput = 67108864L;

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	public const string KillLinesOp = "fx.killfx_lines";

	private static readonly object OpsGate = new object();

	private static (object Core, HashSet<string> Ops)? _ops;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_fxhud_primary");

	public static byte[]? TryReticle(byte[] baseGfx, ReticleBuildSpec spec, IReadOnlyDictionary<string, ReticleBuildSpec>? weapons)
	{
		if (!On("hud_reticle"))
		{
			return null;
		}
		bool flag = spec.NeedsCoreV2 || (weapons?.Values.Any((ReticleBuildSpec w) => w.Shape?.IsV2 ?? false) ?? false);
		return Gfx("hud_reticle", "hud.reticle_build", baseGfx, ReticleBuilderService.LooksLikeReticleGfx, (MgCore core, string input, string output) =>
		{
			JsonElement jsonElement = spec.CoreJson();
			List<object> list = null;
			if (weapons != null)
			{
				list = new List<object>();
				foreach (KeyValuePair<string, ReticleBuildSpec> weapon in weapons)
				{
					Dictionary<string, object> dictionary = new Dictionary<string, object> { ["key"] = weapon.Key };
					foreach (JsonProperty item in weapon.Value.CoreJson().EnumerateObject())
					{
						dictionary[item.Name] = item.Value.Clone();
					}
					list.Add(dictionary);
				}
			}
			return core.HudReticleBuild(input, jsonElement, output, list);
		}, flag ? new Func<MgCoreResult, string>(AcceptReticleV2) : null);
	}

	internal static string? AcceptReticleV2(MgCoreResult r)
	{
		if (r.Result.ValueKind != JsonValueKind.Object || !r.Result.TryGetProperty("spec_version", out var value) || !value.TryGetInt32(out var value2) || value2 < 2)
		{
			return "hud.reticle_core_old";
		}
		return null;
	}

	public static byte[]? TryKillSign(byte[] baseGfx, FxKillSignPart? part)
	{
		if (!On("hud_kill_sign"))
		{
			return null;
		}
		if (part == null && !FxKillSignBuilder.HasSign(baseGfx))
		{
			return null;
		}
		Dictionary<string, object?> p = ((part == null) ? null : new Dictionary<string, object>
		{
			["Place"] = part.Place,
			["Size"] = part.Size,
			["X"] = part.X,
			["Y"] = part.Y,
			["GameCross"] = part.GameCross,
			["Stamp"] = FxKillSignBuilder.StampFor(baseGfx, part)
		});
		return Gfx("hud_kill_sign", "hud.kill_sign_bridge", baseGfx, ReticleBuilderService.LooksLikeReticleGfx, (MgCore core, string input, string output) => core.HudKillSignBridge(input, p, output), AcceptSignV4);
	}

	internal static string? AcceptSignV4(MgCoreResult r)
	{
		if (r.Result.ValueKind != JsonValueKind.Object || !r.Result.TryGetProperty("sign_version", out var value) || !value.TryGetInt32(out var value2) || value2 < 4)
		{
			return "hud.kill_sign_core_old";
		}
		return null;
	}

	internal static Dictionary<string, object?> SignArgs(FxKillSignPart sign, double fps)
	{
		return new Dictionary<string, object>
		{
			["Place"] = sign.Place,
			["Size"] = sign.Size,
			["X"] = sign.X,
			["Y"] = sign.Y,
			["DurationMs"] = sign.DurationMs,
			["Anim"] = sign.Anim,
			["Opacity"] = sign.Opacity,
			["GameCross"] = sign.GameCross,
			["GifSpeed"] = sign.GifSpeed,
			["Loop"] = sign.Loop,
			["StreakMs"] = sign.Streak?.WindowMs ?? 0,
			["StreakBoost"] = sign.Streak?.Boost ?? 0.0,
			["Keys"] = (from k in FxKillSignBuilder.Keys(sign, fps)
				select new double[6] { k.Sx, k.Sy, k.Rot, k.Dx, k.Dy, k.Alpha }).ToList()
		};
	}

	public static byte[]? TryHud(byte[] baseHud, FxAmmoPart? ammo, FxKillSignPart? sign)
	{
		if (!On("hud_ammo"))
		{
			return null;
		}
		return Gfx("hud_ammo", "hud.hud_build", baseHud, FxAmmoHud.LooksLikeHudGfx, (MgCore core, string input, string output) =>
		{
			object ammo2 = ((ammo == null) ? null : ((object)JsonDocument.Parse(ammo.Json()).RootElement.Clone()));
			object sign2 = ((sign == null) ? null : SignArgs(sign, FxKillSignBuilder.HeaderInfo(baseHud).Fps));
			string signDir = ((sign == null) ? null : Path.Combine(FxKillSignStore.Dir, sign.Image));
			return core.HudHudBuild(input, ammo2, sign2, signDir, output, default, allowResize: true);
		}, (sign == null) ? null : new Func<MgCoreResult, string>(AcceptSignV4));
	}

	public static bool TryKillApply(string text, IReadOnlyDictionary<string, string> blocks, out string? merged, out int replaced)
	{
		merged = null;
		replaced = 0;
		if (!On("fx_killfx"))
		{
			return false;
		}
		List<string[]> value = blocks.Select((KeyValuePair<string, string> kv) => new string[2] { kv.Key, kv.Value }).ToList();
		string m = null;
		int rep = 0;
		if (!Json("fx_killfx", "fx.killfx_apply", new Dictionary<string, object>
		{
			["table"] = new Dictionary<string, object> { ["text"] = text },
			["blocks"] = value
		}, (JsonElement r) =>
		{
			if (r.TryGetProperty("error", out var value2) && value2.ValueKind != JsonValueKind.Null)
			{
				return ((bool Ok, string? BadKey))(Ok: false, BadKey: null);
			}
			bool flag = !r.TryGetProperty("text", out var value3);
			if (!flag)
			{
				JsonValueKind valueKind = value3.ValueKind;
				bool flag2 = ((valueKind == JsonValueKind.String || valueKind == JsonValueKind.Null) ? true : false);
				flag = !flag2;
			}
			if (flag)
			{
				return (Ok: false, BadKey: "fx.killfx_bad_answer");
			}
			if (!r.TryGetProperty("replaced", out var value4) || !value4.TryGetInt32(out rep))
			{
				return (Ok: false, BadKey: "fx.killfx_bad_answer");
			}
			m = ((value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
			return ((bool Ok, string? BadKey))(Ok: true, BadKey: null);
		}))
		{
			return false;
		}
		string text2 = m;
		int num = rep;
		merged = text2;
		replaced = num;
		return true;
	}

	public static KillFxInfo? TryKillScan(IEnumerable<(string FileName, string Xml)> tables, bool shipsMods4)
	{
		if (!On("fx_killfx"))
		{
			return null;
		}
		KillFxInfo info = null;
		Json("fx_killfx", "fx.killfx_scan", new Dictionary<string, object>
		{
			["tables"] = tables.Select(((string FileName, string Xml) t) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>();
				(dictionary["name"], dictionary["text"]) = t;
				return dictionary;
			}).ToList(),
			["ships_mods4"] = shipsMods4
		}, (JsonElement r) =>
		{
			string text = S("status");
			string text2 = S("lens_status");
			if (text == null || text2 == null || !r.TryGetProperty("occurrences", out var value) || value.ValueKind != JsonValueKind.Array)
			{
				return (Ok: false, BadKey: "fx.killfx_bad_answer");
			}
			List<KillFxOccurrence> occurrences = (from o in value.EnumerateArray()
				select new KillFxOccurrence(o.GetProperty("file").GetString(), o.GetProperty("index").GetInt32())).ToList();
			List<string> looks = ((r.TryGetProperty("looks", out var value2) && value2.ValueKind == JsonValueKind.Array) ? (from x in value2.EnumerateArray()
				select x.GetString()).ToList() : new List<string>());
			double[] color = ((r.TryGetProperty("color", out var value3) && value3.ValueKind == JsonValueKind.Array) ? (from x in value3.EnumerateArray()
				select x.GetDouble()).ToArray() : null);
			info = new KillFxInfo(text, occurrences, S("body"), looks, color, text2);
			return ((bool Ok, string? BadKey))(Ok: true, BadKey: null);
			string? S(string k)
			{
				if (!r.TryGetProperty(k, out var value4) || value4.ValueKind != JsonValueKind.String)
				{
					return null;
				}
				return value4.GetString();
			}
		});
		return info;
	}

	public static Dictionary<string, string>? TryKillLines(KillFxLines fx)
	{
		if (!On("fx_killfx") || !HasOp("fx.killfx_lines"))
		{
			return null;
		}
		Dictionary<string, string> res = null;
		Json("fx_killfx", "fx.killfx_lines", new Dictionary<string, object>
		{
			["flash"] = Rows(fx.Flash),
			["lens"] = Rows(fx.Lens),
			["intensity"] = fx.Intensity
		}, (JsonElement r) =>
		{
			if (!r.TryGetProperty("blocks", out var value) || value.ValueKind != JsonValueKind.Array)
			{
				return (Ok: false, BadKey: "fx.killfx_bad_answer");
			}
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() != 2 || item[0].ValueKind != JsonValueKind.String || item[1].ValueKind != JsonValueKind.String)
				{
					return (Ok: false, BadKey: "fx.killfx_bad_answer");
				}
				dictionary[item[0].GetString()] = item[1].GetString();
			}
			if (!dictionary.ContainsKey("hud_def_desat_cold_kill") || !dictionary.ContainsKey("hud_def_lensdistortion_subtle"))
			{
				return (Ok: false, BadKey: "fx.killfx_bad_answer");
			}
			res = dictionary;
			return ((bool Ok, string? BadKey))(Ok: true, BadKey: null);
		});
		return res;
		static object Rows(IEnumerable<KillFxLine> ls)
		{
			return ls.Select((KillFxLine l) => new string[3] { l.Var, l.A, l.B }).ToList();
		}
	}

	internal static bool HasOp(string op)
	{
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				return false;
			}
			lock (OpsGate)
			{
				(object, HashSet<string>)? ops = _ops;
				if (!ops.HasValue || ops.GetValueOrDefault().Item1 != core)
				{
					Task<string[]> task = Task.Run(() => core.Ops());
					string[] collection = (task.Wait(Timeout) ? task.Result : Array.Empty<string>());
					_ops = (core, new HashSet<string>(collection, StringComparer.Ordinal));
				}
				return _ops.Value.Ops.Contains(op);
			}
		}
		catch
		{
			return false;
		}
	}

	public static FxFirePreview.Result? TryFirePreview(byte[] core, byte[]? clip, string? explosionFx, IReadOnlyCollection<string>? only)
	{
		if (!On("fx_preview"))
		{
			return null;
		}
		FxFirePreview.Result res = null;
		WithDir("fx_preview", "fx.preview_fire", (string dir) =>
		{
			string outDir = Path.Combine(dir, "out");
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["core"] = Put(dir, "core.ypt", core),
				["out_dir"] = outDir
			};
			if (clip != null)
			{
				dictionary["clip"] = Put(dir, "ptxclipregions.dat", clip);
			}
			if (explosionFx != null)
			{
				dictionary["explosion"] = Put(dir, "explosionfx.dat", Encoding.Latin1.GetBytes(explosionFx));
			}
			if (only != null)
			{
				dictionary["only"] = only.ToList();
			}
			Json("fx_preview", "fx.preview_fire", dictionary, (JsonElement r) =>
			{
				string path = Path.Combine(outDir, "fx.json");
				if (!File.Exists(path) || !r.TryGetProperty("targets", out var value) || value.ValueKind != JsonValueKind.Object || !r.TryGetProperty("textures", out var value2) || value2.ValueKind != JsonValueKind.Array)
				{
					return (Ok: false, BadKey: "fx.preview_no_output");
				}
				Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.Ordinal);
				foreach (JsonElement item in value2.EnumerateArray())
				{
					string text = item.GetString();
					string text2 = ((text == null) ? null : Path.Combine(outDir, "tex", text + ".png"));
					if (text2 == null || !File.Exists(text2))
					{
						return (Ok: false, BadKey: "fx.preview_no_texture");
					}
					dictionary2[text] = "data:image/png;base64," + Convert.ToBase64String(File.ReadAllBytes(text2));
				}
				Dictionary<string, List<string>> dictionary3 = new Dictionary<string, List<string>>(StringComparer.Ordinal);
				foreach (JsonProperty item2 in value.EnumerateObject())
				{
					dictionary3[item2.Name] = (from x in item2.Value.EnumerateArray()
						select x.GetString()).ToList();
				}
				using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllBytes(path));
				res = new FxFirePreview.Result
				{
					Fx = jsonDocument.RootElement.Clone(),
					Tex = dictionary2,
					Targets = dictionary3
				};
				return ((bool Ok, string? BadKey))(Ok: true, BadKey: null);
			});
		});
		return res;
	}

	public static TracerPackBuilder.Pack? TryTracerPack(byte[] core, byte[] clip, IReadOnlyDictionary<string, string> tracerFx, IEnumerable<string>? extraEffects)
	{
		if (!On("fx_preview"))
		{
			return null;
		}
		TracerPackBuilder.Pack pack = null;
		WithDir("fx_preview", "fx.preview_tracer", (string dir) =>
		{
			string outDir = Path.Combine(dir, "out");
			Dictionary<string, object> dictionary = new Dictionary<string, object>
			{
				["core"] = Put(dir, "core.ypt", core),
				["clip"] = Put(dir, "ptxclipregions.dat", clip),
				["tracer_fx"] = tracerFx.ToDictionary((KeyValuePair<string, string> kv) => kv.Key, (KeyValuePair<string, string> kv) => kv.Value, StringComparer.Ordinal),
				["out_dir"] = outDir
			};
			List<string> list = extraEffects?.Where((string e) => !string.IsNullOrEmpty(e)).Distinct(StringComparer.Ordinal).ToList();
			if (list != null && list.Count > 0)
			{
				dictionary["extra"] = list;
			}
			Json("fx_preview", "fx.preview_tracer", dictionary, (JsonElement r) =>
			{
				string text = S("json");
				string text2 = S("hash");
				if (text == null || text2 == null || !File.Exists(Path.Combine(outDir, text)))
				{
					return (Ok: false, BadKey: "fx.preview_no_output");
				}
				TracerPackBuilder.Pack pack2 = new TracerPackBuilder.Pack
				{
					Hash = text2,
					Json = File.ReadAllBytes(Path.Combine(outDir, text)),
					Gated = B("gated"),
					None = B("none"),
					CoreUnparsed = B("core_unparsed")
				};
				if (r.TryGetProperty("textures", out var value) && value.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item in value.EnumerateArray())
					{
						string text3 = item.GetString();
						string text4 = ((text3 == null) ? null : Path.Combine(outDir, "tex", text3 + ".png"));
						if (text4 == null || !File.Exists(text4))
						{
							return (Ok: false, BadKey: "fx.preview_no_texture");
						}
						pack2.Textures[text3] = File.ReadAllBytes(text4);
					}
				}
				if (r.TryGetProperty("notes", out var value2) && value2.ValueKind == JsonValueKind.Array)
				{
					pack2.Notes.AddRange(from x in value2.EnumerateArray()
						select x.GetString() ?? "");
				}
				pack = pack2;
				return ((bool Ok, string? BadKey))(Ok: true, BadKey: null);
				bool B(string k)
				{
					if (r.TryGetProperty(k, out var value3))
					{
						return value3.ValueKind == JsonValueKind.True;
					}
					return false;
				}
				string? S(string k)
				{
					if (!r.TryGetProperty(k, out var value3) || value3.ValueKind != JsonValueKind.String)
					{
						return null;
					}
					return value3.GetString();
				}
			});
		});
		return pack;
	}

	private static void WithDir(string area, string op, Action<string> body)
	{
		string text = Path.Combine(Root, "primary_" + Guid.NewGuid().ToString("N").Substring(0, 12));
		try
		{
			Directory.CreateDirectory(text);
			body(text);
		}
		catch (Exception ex)
		{
			CorePrimary.Log(area, op, "error", "fx.prepare", 0L, null, ex.GetType().Name);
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

	private static string Put(string dir, string name, byte[] bytes)
	{
		string text = Path.Combine(dir, name);
		File.WriteAllBytes(text, bytes);
		return text;
	}

	private static bool Json(string area, string op, Dictionary<string, object?> args, Func<JsonElement, (bool Ok, string? BadKey)> accept)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		string text = "error";
		string key = "fx.exception";
		string coreMessage = null;
		bool flag = false;
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				text = "unavailable";
				key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				coreMessage = mgCoreLoadResult.Message;
				return false;
			}
			Task<MgCoreResult> task = Task.Run(() => core.RunAsync(op, args));
			if (!task.Wait(Timeout))
			{
				text = "refused";
				key = "fx.timeout";
				return false;
			}
			MgCoreResult result = task.Result;
			if (!result.Ok)
			{
				text = "refused";
				key = result.Error?.Key ?? $"core.code_{result.Code}";
				coreMessage = result.Error?.Message;
				return false;
			}
			if (result.Result.ValueKind != JsonValueKind.Object)
			{
				text = "refused";
				key = "fx.bad_answer";
				return false;
			}
			var (flag2, text2) = accept(result.Result);
			if (!flag2 && text2 != null)
			{
				text = "refused";
				key = text2;
				return false;
			}
			text = "core";
			key = null;
			flag = flag2;
			return flag2;
		}
		catch (Exception ex)
		{
			text = "error";
			key = "fx.exception";
			coreMessage = ex.GetType().Name;
			return false;
		}
		finally
		{
			CorePrimary.Log(area, op, text, key, stopwatch.ElapsedMilliseconds, (text == "core" && !flag) ? "csharp_message" : null, coreMessage);
		}
	}

	private static bool On(string flag)
	{
		try
		{
			return CorePrimary.On(flag);
		}
		catch
		{
			return false;
		}
	}

	private static byte[]? Gfx(string area, string op, byte[] input, Func<byte[], bool> valid, Func<MgCore, string, string, Task<MgCoreResult>> call, Func<MgCoreResult, string?>? accept = null)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		string result = "error";
		string key = "hud.exception";
		string coreMessage = null;
		string text = Path.Combine(Root, "primary_" + Guid.NewGuid().ToString("N").Substring(0, 12));
		try
		{
			if (input.LongLength > 67108864)
			{
				result = "refused";
				key = "hud.input_too_big";
				return null;
			}
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				result = "unavailable";
				key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				coreMessage = mgCoreLoadResult.Message;
				return null;
			}
			Directory.CreateDirectory(text);
			string inPath = Path.Combine(text, "in.gfx");
			string outPath = Path.Combine(text, "out.gfx");
			File.WriteAllBytes(inPath, input);
			Task<MgCoreResult> task = Task.Run(() => call(core, inPath, outPath));
			if (!task.Wait(Timeout))
			{
				result = "refused";
				key = "hud.timeout";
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
				return null;
			}
			MgCoreResult result2 = task.Result;
			if (!result2.Ok)
			{
				result = "refused";
				key = result2.Error?.Key ?? $"core.code_{result2.Code}";
				coreMessage = result2.Error?.Message;
				return null;
			}
			string text2 = accept?.Invoke(result2);
			if (text2 != null)
			{
				result = "refused";
				key = text2;
				return null;
			}
			if (!File.Exists(outPath))
			{
				result = "refused";
				key = "hud.no_output";
				return null;
			}
			byte[] array = File.ReadAllBytes(outPath);
			if (array.Length < 16 || array[0] != 71 || array[1] != 70 || array[2] != 88 || !valid(array))
			{
				result = "refused";
				key = "hud.bad_output";
				return null;
			}
			result = "core";
			key = null;
			return array;
		}
		catch (Exception ex)
		{
			result = "error";
			key = "hud.exception";
			coreMessage = ex.GetType().Name;
			return null;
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
			CorePrimary.Log(area, op, result, key, stopwatch.ElapsedMilliseconds, null, coreMessage);
		}
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null)
	{
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromSeconds(60.0);
	}
}
