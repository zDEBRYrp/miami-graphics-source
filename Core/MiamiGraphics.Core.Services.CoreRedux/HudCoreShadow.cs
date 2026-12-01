using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.Fx;
using MiamiGraphics.Core.Services.GameFonts;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class HudCoreShadow
{
	internal enum Measure
	{
		Reticle,
		KillSign,
		Hud,
		Bytes,
		Minimap,
		Parts
	}

	public sealed class Ticket
	{
		internal string Op = "";

		internal string Name = "";

		internal string Dir = "";

		internal string Input = "";

		internal string Out = "";

		internal Measure How;

		internal Task<Outcome> Core;
	}

	internal sealed class Outcome
	{
		public string? Result;

		public string? Key;

		public string? Detail;

		public long Ms = -1L;

		public JsonElement Json;

		public string Version = "";
	}

	internal const long MaxInput = 67108864L;

	private static readonly object Gate = new object();

	private static string? _tripped;

	private static readonly List<Task> Running = new List<Task>();

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	internal const int KeepDiffsMax = 5;

	private static int _kept;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_hud_shadow");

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

	public static string DiffsDir => Path.Combine(Path.GetDirectoryName(CoreShadowJournal.Hud.FilePath), "core-hud-diffs");

	public static string? OffReason()
	{
		object obj = HudCoreShadowSwitch.DisabledReason();
		if (obj == null)
		{
			if (TrippedBy != null)
			{
				return "hud.tripped";
			}
			obj = null;
		}
		return (string?)obj;
	}

	public static Ticket? StartReticle(byte[] input, ReticleBuildSpec spec, IReadOnlyDictionary<string, ReticleBuildSpec>? weapons)
	{
		if (!spec.NeedsCoreV2)
		{
			IReadOnlyDictionary<string, ReticleBuildSpec>? readOnlyDictionary = weapons;
			if (readOnlyDictionary == null || !readOnlyDictionary.Values.Any((ReticleBuildSpec w) => w.Shape?.IsV2 ?? false))
			{
				return Start("hud.reticle_build", "hud_reticle.gfx", input, Measure.Reticle, (MgCore core, Ticket t, CancellationToken ct) =>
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
					return core.HudReticleBuild(t.Input, jsonElement, t.Out, list, ct);
				});
			}
		}
		return null;
	}

	public static Ticket? StartKillSign(byte[] input, FxKillSignPart? part)
	{
		if (part == null)
		{
			return null;
		}
		Dictionary<string, object?> p = new Dictionary<string, object>
		{
			["Place"] = part.Place,
			["Size"] = part.Size,
			["X"] = part.X,
			["Y"] = part.Y
		};
		return Start("hud.kill_sign_bridge", "hud_reticle.gfx", input, Measure.KillSign, (MgCore core, Ticket t, CancellationToken ct) => core.HudKillSignBridge(t.Input, p, t.Out, ct));
	}

	public static Ticket? StartHudBuild(byte[] input, FxAmmoPart? ammo, FxKillSignPart? sign)
	{
		object a = null;
		object s = null;
		string signDir = null;
		try
		{
			if (ammo != null)
			{
				a = JsonDocument.Parse(ammo.Json()).RootElement.Clone();
			}
			if (sign != null)
			{
				s = JsonSerializer.SerializeToElement(sign);
				signDir = Path.Combine(FxKillSignStore.Dir, sign.Image);
			}
		}
		catch
		{
			return null;
		}
		return Start("hud.hud_build", "hud.gfx", input, Measure.Hud, (MgCore core, Ticket t, CancellationToken ct) => core.HudHudBuild(t.Input, a, s, signDir, t.Out, ct));
	}

	public static Ticket? StartMinimapTweaks(byte[] input, MinimapTweaks tweaks)
	{
		string kv;
		try
		{
			kv = MinimapTweaksKv.ToKv(tweaks);
		}
		catch
		{
			return null;
		}
		if (kv == null)
		{
			if (OffReason() == null)
			{
				Write(new HudShadowRecord
				{
					Op = "minimap.tweaks",
					Name = "minimap.gfx",
					Result = "skipped",
					Key = "minimap.setting_semicolon"
				});
			}
			return null;
		}
		return Start("minimap.tweaks", "minimap.gfx", input, Measure.Minimap, (MgCore core, Ticket t, CancellationToken ct) => core.RunAsync("minimap.tweaks", new Dictionary<string, object>
		{
			["gfx"] = t.Input,
			["out"] = t.Out,
			["settings"] = kv
		}, null, ct));
	}

	public static byte[]? TryMinimapTweaksPrimary(byte[]? gfx, MinimapTweaks tweaks, out bool changed)
	{
		changed = false;
		try
		{
			if (gfx == null || gfx.Length <= 0 || !CorePrimary.On("minimap_tweaks"))
			{
				return null;
			}
		}
		catch
		{
			return null;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		string result = "error";
		string key = "hud.exception";
		string coreMessage = null;
		string text = Path.Combine(Root, "primary_" + Guid.NewGuid().ToString("N").Substring(0, 12));
		try
		{
			if (gfx.LongLength > 67108864)
			{
				result = "refused";
				key = "hud.input_too_big";
				return null;
			}
			string text2;
			try
			{
				text2 = MinimapTweaksKv.ToKv(tweaks);
			}
			catch
			{
				text2 = null;
			}
			if (text2 == null)
			{
				result = "refused";
				key = "minimap.setting_semicolon";
				return null;
			}
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				result = "unavailable";
				key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				return null;
			}
			Directory.CreateDirectory(text);
			string text3 = Path.Combine(text, "minimap.gfx");
			File.WriteAllBytes(text3, gfx);
			string text4 = Path.Combine(text, "out.gfx");
			Dictionary<string, object?> args = new Dictionary<string, object>
			{
				["gfx"] = text3,
				["out"] = text4,
				["settings"] = text2
			};
			Task<MgCoreResult> task = Task.Run(() => core.RunAsync("minimap.tweaks", args));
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
			bool flag = result2.Result.ValueKind == JsonValueKind.Object && result2.Result.TryGetProperty("changed", out var value) && value.ValueKind == JsonValueKind.True;
			byte[] array;
			if (flag)
			{
				if (!File.Exists(text4))
				{
					result = "refused";
					key = "minimap.no_output";
					return null;
				}
				array = File.ReadAllBytes(text4);
				if (array.Length < 10000 || array[0] != 71 || array[1] != 70 || array[2] != 88)
				{
					result = "refused";
					key = "minimap.bad_output";
					return null;
				}
			}
			else
			{
				array = (byte[])gfx.Clone();
			}
			changed = flag;
			result = "core";
			key = null;
			return array;
		}
		catch (Exception)
		{
			result = "error";
			key = "hud.exception";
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
			CorePrimary.Log("minimap_tweaks", "minimap.tweaks", result, key, stopwatch.ElapsedMilliseconds, null, coreMessage);
		}
	}

	internal static Ticket? StartPart(string op, string name, byte[] input, Func<MgCore, Ticket, CancellationToken, Task<MgCoreResult>> call)
	{
		return Start(op, name, input, Measure.Parts, call);
	}

	public static Ticket? StartFontBuild(byte[] stockLib, string fontPath, IReadOnlyList<string> slots)
	{
		return Start("hud.font_build", "font_lib.gfx", stockLib, Measure.Bytes, (MgCore core, Ticket t, CancellationToken ct) =>
		{
			string text = Path.Combine(t.Dir, "font" + Path.GetExtension(fontPath).ToLowerInvariant());
			File.Copy(fontPath, text, overwrite: true);
			return core.RunAsync("hud.font_build", new Dictionary<string, object>
			{
				["gfx"] = t.Input,
				["font"] = text,
				["slots"] = slots,
				["out"] = t.Out
			}, null, ct);
		});
	}

	public static Ticket? StartNametags(byte[] lib, GameFontBody? main, GameFontBody? cond, bool remove)
	{
		if (!remove)
		{
			if ((object)main == null)
			{
				return null;
			}
			try
			{
				Dictionary<string, GameFontBody> dictionary = GameFontLib.ExtractBodies(lib, new string[2] { "$Font2", "$Font2_cond" });
				if (!dictionary.TryGetValue("$Font2", out var value) || !value.Data.AsSpan().SequenceEqual(main.Data))
				{
					goto IL_00ac;
				}
				bool num;
				if ((object)cond != null)
				{
					if (!dictionary.TryGetValue("$Font2_cond", out var value2))
					{
						goto IL_00ac;
					}
					num = value2.Data.AsSpan().SequenceEqual(cond.Data);
				}
				else
				{
					num = !dictionary.ContainsKey("$Font2_cond");
				}
				if (!num)
				{
					goto IL_00ac;
				}
				goto end_IL_001e;
				IL_00ac:
				if (OffReason() == null)
				{
					Write(new HudShadowRecord
					{
						Op = "hud.font_nametags",
						Name = "font_lib.gfx",
						Result = "skipped",
						Key = "hud.nametags_foreign_source"
					});
				}
				return null;
				end_IL_001e:;
			}
			catch
			{
				return null;
			}
		}
		return Start("hud.font_nametags", "font_lib.gfx", lib, Measure.Bytes, (MgCore core, Ticket t, CancellationToken ct) => core.HudFontNametags(t.Input, t.Out, remove, ct));
	}

	public static void FontRead(byte[] lib, IReadOnlyList<GameFontLib.FontTag> mg, long mgMs)
	{
		Ticket t = Start("hud.font_read", "font_lib.gfx", lib, Measure.Bytes, (MgCore core, Ticket ticket, CancellationToken ct) => core.HudFontRead(ticket.Input, ct));
		if (t == null)
		{
			return;
		}
		List<string> mgList = mg.Select((GameFontLib.FontTag f) => $"{f.Symbol}|{f.CharId}|{f.Code}|{f.Face}|{f.BodyLength}|{f.BodySha}").ToList();
		Track(t.Core.ContinueWith((Task<Outcome> c) =>
		{
			Outcome result = c.Result;
			HudShadowRecord hudShadowRecord = Base(t, result);
			hudShadowRecord.MgMs = mgMs;
			try
			{
				if (result.Result != null)
				{
					hudShadowRecord.Result = result.Result;
				}
				else
				{
					List<string> list = result.Json.GetProperty("fonts").EnumerateArray().Select((JsonElement f) =>
					{
						string text = f.GetProperty("body_sha").GetString() ?? "";
						return $"{f.GetProperty("symbol").GetString()}|{f.GetProperty("char_id").GetInt32()}|{f.GetProperty("code").GetInt32()}|{f.GetProperty("face").GetString()}|{f.GetProperty("body_length").GetInt32()}|{((text.Length > 16) ? text.Substring(0, 16) : text).ToLowerInvariant()}";
					})
						.ToList();
					if (list.SequenceEqual(mgList))
					{
						hudShadowRecord.Result = "equal";
					}
					else
					{
						hudShadowRecord.Result = "diff";
						hudShadowRecord.Diffs = new List<string> { "fonts" };
						hudShadowRecord.Detail = $"шрифтов ядро {list.Count}, MG {mgList.Count}; ядро [{string.Join(", ", list.Except(mgList).Take(2))}] MG [{string.Join(", ", mgList.Except(list).Take(2))}]";
					}
				}
			}
			catch (Exception ex)
			{
				hudShadowRecord.Result = "error";
				hudShadowRecord.Key = "hud.compare";
				hudShadowRecord.Detail = ex.GetType().Name + ": " + ex.Message;
			}
			finally
			{
				Cleanup(t);
				Write(hudShadowRecord);
			}
		}, TaskScheduler.Default));
	}

	public static void Finish(Ticket? t, byte[]? mgOut, string? mgError, long mgMs)
	{
		if (t != null)
		{
			Track(t.Core.ContinueWith((Task<Outcome> c) =>
			{
				Compare(t, mgOut, mgError, mgMs, c.Result);
			}, TaskScheduler.Default));
		}
	}

	public static Task DrainAsync()
	{
		lock (Gate)
		{
			return Task.WhenAll(Running.ToArray());
		}
	}

	private static Ticket? Start(string op, string name, byte[] input, Measure how, Func<MgCore, Ticket, CancellationToken, Task<MgCoreResult>> call)
	{
		try
		{
			if (OffReason() != null)
			{
				return null;
			}
			if (input.LongLength > 67108864)
			{
				Write(new HudShadowRecord
				{
					Op = op,
					Name = name,
					Bytes = input.LongLength,
					Result = "skipped",
					Key = "hud.input_too_big"
				});
				return null;
			}
			Ticket t = new Ticket
			{
				Op = op,
				Name = name,
				How = how
			};
			try
			{
				t.Dir = Path.Combine(Root, Guid.NewGuid().ToString("N").Substring(0, 12));
				Directory.CreateDirectory(t.Dir);
				t.Input = Path.Combine(t.Dir, "in.gfx");
				t.Out = Path.Combine(t.Dir, "core.gfx");
				File.WriteAllBytes(t.Input, input);
			}
			catch (Exception ex)
			{
				Cleanup(t);
				Write(new HudShadowRecord
				{
					Op = op,
					Name = name,
					Result = "skipped",
					Key = "hud.prepare",
					Detail = ex.GetType().Name
				});
				return null;
			}
			t.Core = Task.Run(() => RunAsync(t, call));
			return t;
		}
		catch
		{
			return null;
		}
	}

	private static async Task<Outcome> RunAsync(Ticket t, Func<MgCore, Ticket, CancellationToken, Task<MgCoreResult>> call)
	{
		Outcome o = new Outcome();
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				o.Result = "core_unavailable";
				o.Key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				o.Detail = mgCoreLoadResult.Message;
				Trip(o.Key, mgCoreLoadResult.Message);
				return o;
			}
			o.Version = CoreReduxDll.BuildOf(core);
			Stopwatch sw = Stopwatch.StartNew();
			MgCoreResult mgCoreResult;
			using (CancellationTokenSource cts = new CancellationTokenSource(Timeout))
			{
				try
				{
					mgCoreResult = await call(core, t, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (OperationCanceledException)
				{
					o.Ms = sw.ElapsedMilliseconds;
					o.Result = "timeout";
					o.Key = "hud.timeout";
					return o;
				}
			}
			o.Ms = sw.ElapsedMilliseconds;
			if (!mgCoreResult.Ok)
			{
				o.Result = "core_refused";
				o.Key = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
				o.Detail = mgCoreResult.Error?.Message;
				return o;
			}
			o.Json = mgCoreResult.Result;
			return o;
		}
		catch (Exception ex2)
		{
			o.Result = "error";
			o.Key = "hud.core_exception";
			o.Detail = ex2.GetType().Name + ": " + ex2.Message;
			return o;
		}
	}

	private static HudShadowRecord Base(Ticket t, Outcome o)
	{
		return new HudShadowRecord
		{
			Op = t.Op,
			Name = t.Name,
			CoreMs = o.Ms,
			CoreVersion = o.Version,
			Key = o.Key,
			Detail = o.Detail
		};
	}

	private static void Compare(Ticket t, byte[]? mgOut, string? mgError, long mgMs, Outcome o)
	{
		HudShadowRecord hudShadowRecord = Base(t, o);
		hudShadowRecord.MgMs = mgMs;
		hudShadowRecord.Bytes = mgOut?.LongLength ?? 0;
		try
		{
			if (mgOut == null)
			{
				hudShadowRecord.MgError = mgError;
				string result = o.Result;
				string result2;
				if (result == "core_refused")
				{
					result2 = "both_refused";
				}
				else
				{
					result2 = ((result != null) ? o.Result : "mg_failed");
				}
				hudShadowRecord.Result = result2;
				return;
			}
			if (o.Result != null)
			{
				hudShadowRecord.Result = o.Result;
				return;
			}
			byte[] array = File.ReadAllBytes(t.Input);
			byte[] core = (File.Exists(t.Out) ? File.ReadAllBytes(t.Out) : array);
			HudShadowMeasure.Verdict verdict = t.How switch
			{
				Measure.Reticle => HudShadowMeasure.Reticle(array, core, mgOut), 
				Measure.KillSign => HudShadowMeasure.KillSign(array, core, mgOut), 
				Measure.Hud => HudShadowMeasure.Hud(array, core, mgOut), 
				Measure.Minimap => HudShadowMeasure.Minimap(array, core, mgOut), 
				Measure.Parts => HudShadowMeasure.Parts(core, mgOut), 
				_ => HudShadowMeasure.Bytes(core, mgOut), 
			};
			hudShadowRecord.Result = (verdict.Equal ? "equal" : "diff");
			hudShadowRecord.Diffs = verdict.Diffs;
			hudShadowRecord.FfdecOnly = verdict.FfdecOnly;
			hudShadowRecord.NewTags = verdict.NewTags;
			hudShadowRecord.Methods = verdict.Methods;
			if (!verdict.Equal || verdict.Detail != null)
			{
				hudShadowRecord.Detail = verdict.Detail;
			}
			if (!verdict.Equal)
			{
				hudShadowRecord.Kept = KeepDiff(t, mgOut);
			}
		}
		catch (Exception ex)
		{
			hudShadowRecord.Result = "error";
			hudShadowRecord.Key = "hud.compare";
			hudShadowRecord.Detail = ex.GetType().Name + ": " + ex.Message;
		}
		finally
		{
			Cleanup(t);
			Write(hudShadowRecord);
		}
	}

	private static string? KeepDiff(Ticket t, byte[] mgOut)
	{
		try
		{
			if (new FileInfo(t.Input).Length > 8388608 || Interlocked.Increment(ref _kept) > 5)
			{
				return null;
			}
			string text = Path.Combine(DiffsDir, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "_" + t.Op.Replace('.', '_'));
			Directory.CreateDirectory(text);
			File.Copy(t.Input, Path.Combine(text, "input.gfx"));
			File.WriteAllBytes(Path.Combine(text, "mg.gfx"), mgOut);
			if (File.Exists(t.Out))
			{
				File.Copy(t.Out, Path.Combine(text, "core.gfx"));
			}
			return text;
		}
		catch
		{
			return null;
		}
	}

	private static void Track(Task task)
	{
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
				Console.WriteLine("[MgCore] hud: тень прицела и шрифтов выключена до конца запуска: " + key + (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")")));
			}
			catch
			{
			}
		}
	}

	private static void Cleanup(Ticket t)
	{
		try
		{
			if (t.Dir.Length > 0)
			{
				Directory.Delete(t.Dir, recursive: true);
			}
		}
		catch
		{
		}
	}

	private static void Write(HudShadowRecord rec)
	{
		CoreShadowJournal.Hud.Write(rec.ToLogLine(), rec.ToJson());
	}

	internal static void ResetForTests(string? root = null, Func<MgCoreLoadResult>? load = null)
	{
		lock (Gate)
		{
			_tripped = null;
		}
		Interlocked.Exchange(ref _kept, 0);
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromSeconds(30.0);
	}
}
