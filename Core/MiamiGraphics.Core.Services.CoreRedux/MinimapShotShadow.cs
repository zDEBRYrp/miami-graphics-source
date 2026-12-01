using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ImageMagick;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.ReduxShots;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class MinimapShotShadow
{
	internal sealed record Side(List<byte[]> Frames, MinimapPreviewRenderer.Rect Canvas, List<string> Notes, bool Multi);

	internal const int MaxPending = 12;

	internal const long MaxInput = 67108864L;

	private static readonly SemaphoreSlim Slots = new SemaphoreSlim(1);

	private static readonly object Gate = new object();

	private static string? _tripped;

	private static readonly List<Task> Running = new List<Task>();

	private static int _pending;

	private static string? _rootOverride;

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	internal static TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(3.0);

	internal static string Root => _rootOverride ?? Path.Combine(Path.GetTempPath(), "mg_hud_shadow", "shot");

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
			if (MinimapShotShadowSwitch.DisabledReason() == null)
			{
				return TrippedBy != null;
			}
			return true;
		}
	}

	public static void Hud(byte[]? gfx, byte[]? ytd, byte[]? fontLib, int hp, int ar, double zoom, bool big, MinimapPreviewPipeline.HudShot? mg, string? mgError, long mgMs)
	{
		try
		{
			if (Off || gfx == null || gfx.Length <= 0 || gfx.LongLength > 67108864)
			{
				return;
			}
			gfx = gfx.ToArray();
			ytd = ytd?.ToArray();
			fontLib = fontLib?.ToArray();
			List<byte[]> frames = (((object)mg == null) ? null : new List<byte[]> { mg.Png });
			Side mg2 = (((object)mg == null) ? null : new Side(frames, mg.Canvas, mg.Notes.ToList(), Multi: false));
			Launch(big ? "hud_big" : "hud", hp, ar, mgMs, mg2, mgError, (string dir) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["gfx"] = Put(dir, "minimap.gfx", gfx),
					["out"] = Path.Combine(dir, "shot"),
					["hp"] = hp,
					["ar"] = ar,
					["zoom"] = zoom,
					["arrow_scale"] = 0.0,
					["big"] = big,
					["canvas"] = new double[4] { 0.0, 0.0, 191.0, 136.0 }
				};
				if (fontLib != null)
				{
					dictionary["font_libs"] = new string[1] { Put(dir, "fontlib.gfx", fontLib) };
				}
				if (ytd != null)
				{
					dictionary["ytds"] = new string[1] { Put(dir, "minimap.ytd", ytd) };
				}
				return dictionary;
			}, firstOnly: true);
		}
		catch
		{
		}
	}

	public static void Variant(string name, MinimapPreviewPipeline.Inputs inp, string template, MinimapPreviewRenderer.Options o, MinimapPreviewRenderer.Result? mg, string? mgError, long mgMs)
	{
		try
		{
			if (Off || !File.Exists(inp.Gfx) || new FileInfo(inp.Gfx).Length > 67108864)
			{
				return;
			}
			List<byte[]> list = null;
			if (mg != null)
			{
				list = new List<byte[]>();
				if (mg.Multi)
				{
					for (int i = 0; i < mg.Frames; i++)
					{
						list.Add(File.ReadAllBytes(Path.Combine(mg.Out, $"f{i:0000}.png")));
					}
				}
				else
				{
					list.Add(File.ReadAllBytes(mg.Out));
				}
			}
			byte[] gfx = File.ReadAllBytes(inp.Gfx);
			byte[] ytd = ((inp.Ytd != null && File.Exists(inp.Ytd)) ? File.ReadAllBytes(inp.Ytd) : null);
			List<(string, byte[])> libs = (from f in inp.FontLibs.Where(File.Exists)
				select (Path.GetFileName(f), File.ReadAllBytes(f))).ToList();
			string fallback = Path.Combine(template, "font_lib_efigs.gfx");
			string radar = Path.Combine(template, o.Big ? "radar_vex_big.png" : "radar_vex.png");
			string texDir = Path.Combine(template, "ytd");
			Side mg2 = ((mg == null) ? null : new Side(list, mg.Canvas, mg.Notes.ToList(), mg.Multi));
			Launch(name, o.Hp, o.Ar, mgMs, mg2, mgError, (string dir) =>
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>
				{
					["gfx"] = Put(dir, "minimap.gfx", gfx),
					["out"] = Path.Combine(dir, "shot"),
					["zoom"] = o.Zoom,
					["hp"] = o.Hp,
					["ar"] = o.Ar,
					["anim"] = o.Anim,
					["loop_auto"] = o.LoopAuto,
					["auto_canvas"] = o.AutoCanvas,
					["arrow_scale"] = o.ArrowScale,
					["arrow_y"] = o.ArrowY,
					["big"] = o.Big,
					["big_k"] = o.BigK,
					["hit_alpha"] = o.HitAlpha,
					["window_std"] = o.WindowStd,
					["big_pad"] = o.BigPad,
					["clip_stage"] = o.ClipStage,
					["step"] = o.Step,
					["min_hp"] = o.MinHp,
					["every"] = o.Every,
					["lead"] = o.Lead,
					["tail"] = o.Tail,
					["fps"] = o.Fps
				};
				MinimapPreviewRenderer.Rect? canvas = o.Canvas;
				if (canvas.HasValue)
				{
					MinimapPreviewRenderer.Rect valueOrDefault = canvas.GetValueOrDefault();
					dictionary["canvas"] = new double[4] { valueOrDefault.X0, valueOrDefault.Y0, valueOrDefault.X1, valueOrDefault.Y1 };
				}
				if (libs.Count > 0)
				{
					dictionary["font_libs"] = libs.Select(((string, byte[]) l, int value) => Put(dir, $"lib{value}_{l.Item1}", l.Item2)).ToArray();
				}
				if (File.Exists(fallback))
				{
					dictionary["font_fallback"] = fallback;
				}
				if (Directory.Exists(texDir))
				{
					dictionary["textures"] = new string[1] { texDir };
				}
				if (ytd != null)
				{
					dictionary["ytds"] = new string[1] { Put(dir, "minimap.ytd", ytd) };
				}
				if (File.Exists(radar))
				{
					dictionary["radar"] = radar;
				}
				return dictionary;
			}, firstOnly: false);
		}
		catch
		{
		}
	}

	public static MinimapPreviewPipeline.HudShot? TryHudPrimary(byte[]? gfx, byte[]? ytd, byte[]? fontLib, int hp, int ar, double zoom, bool big)
	{
		try
		{
			if (gfx == null || gfx.Length <= 0 || !CorePrimary.On("minimap_preview"))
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
		string text = Path.Combine(Root, "primary_" + Guid.NewGuid().ToString("N").Substring(0, 12));
		try
		{
			if (gfx.LongLength > 67108864)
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
				return null;
			}
			Directory.CreateDirectory(text);
			Dictionary<string, object?> args = new Dictionary<string, object>
			{
				["gfx"] = Put(text, "minimap.gfx", gfx),
				["out"] = Path.Combine(text, "shot"),
				["hp"] = hp,
				["ar"] = ar,
				["zoom"] = zoom,
				["arrow_scale"] = 0.0,
				["big"] = big,
				["canvas"] = new double[4] { 0.0, 0.0, 191.0, 136.0 }
			};
			if (fontLib != null)
			{
				args["font_libs"] = new string[1] { Put(text, "fontlib.gfx", fontLib) };
			}
			if (ytd != null)
			{
				args["ytds"] = new string[1] { Put(text, "minimap.ytd", ytd) };
			}
			Task<MgCoreResult> task = Task.Run(() => core.RunAsync("hud.minimap_shot", args));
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
				return null;
			}
			Side side = CoreSide(result2.Result, firstOnly: true);
			if (side.Frames.Count == 0 || side.Frames[0].Length == 0)
			{
				result = "refused";
				key = "hud.no_frame";
				return null;
			}
			result = "core";
			key = null;
			return new MinimapPreviewPipeline.HudShot(side.Frames[0], side.Canvas, side.Notes);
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
			CorePrimary.Log("minimap_preview", "hud.minimap_shot", result, key, stopwatch.ElapsedMilliseconds);
		}
	}

	internal static (double Mean, double Bad) FrameDiff(byte[] a, byte[] b, bool skipCut)
	{
		double num = 0.0;
		long num2 = 0L;
		long num3 = 0L;
		int num4 = Math.Min(a.Length, b.Length) / 4 * 4;
		for (int i = 0; i < num4; i += 4)
		{
			num3++;
			if (!skipCut || a[i + 3] + 8 >= b[i + 3])
			{
				double num5 = (double)(int)a[i + 3] / 255.0;
				double num6 = (double)(int)b[i + 3] / 255.0;
				double num7 = Math.Abs((double)(int)a[i] * num5 - (double)(int)b[i] * num6);
				double num8 = Math.Abs((double)(int)a[i + 1] * num5 - (double)(int)b[i + 1] * num6);
				double num9 = Math.Abs((double)(int)a[i + 2] * num5 - (double)(int)b[i + 2] * num6);
				double num10 = Math.Abs((double)(int)a[i + 3] - (double)(int)b[i + 3]);
				num += (num7 + num8 + num9 + num10) / 4.0;
				if (num7 > 32.0 || num8 > 32.0 || num9 > 32.0 || num10 > 32.0)
				{
					num2++;
				}
			}
		}
		return (Mean: num / (double)Math.Max(1L, num3), Bad: (double)num2 / (double)Math.Max(1L, num3));
	}

	private static ShotImage Load(byte[] png)
	{
		using MagickImage m = new MagickImage(png);
		return ShotImage.FromMagick(m);
	}

	internal static (List<string> Diffs, string Summary) Compare(Side mg, Side core)
	{
		List<string> list = new List<string>();
		int num = Math.Min(mg.Frames.Count, core.Frames.Count);
		if (mg.Frames.Count != core.Frames.Count)
		{
			list.Add($"кадров MG {mg.Frames.Count}, ядро {core.Frames.Count}");
		}
		if (mg.Multi != core.Multi)
		{
			list.Add($"multi MG {mg.Multi}, ядро {core.Multi}");
		}
		if (!Near(mg.Canvas, core.Canvas))
		{
			list.Add("рамка MG " + R(mg.Canvas) + " / ядро " + R(core.Canvas));
		}
		SortedSet<string> sortedSet = new SortedSet<string>(mg.Notes, StringComparer.Ordinal);
		SortedSet<string> sortedSet2 = new SortedSet<string>(core.Notes, StringComparer.Ordinal);
		if (!sortedSet.SetEquals(sortedSet2))
		{
			list.Add("заметки: только MG [" + string.Join("; ", sortedSet.Except(sortedSet2)) + "], только ядро [" + string.Join("; ", sortedSet2.Except(sortedSet)) + "]");
		}
		double num2 = 0.0;
		double num3 = 0.0;
		int num4 = 0;
		int num5 = 0;
		int num6 = 0;
		for (int i = 0; i < num; i++)
		{
			ShotImage shotImage = Load(mg.Frames[i]);
			ShotImage shotImage2 = Load(core.Frames[i]);
			if (shotImage.Width != shotImage2.Width || shotImage.Height != shotImage2.Height)
			{
				if (num6++ == 0)
				{
					list.Add($"кадр {i}: размер MG {shotImage.Width}x{shotImage.Height}, ядро {shotImage2.Width}x{shotImage2.Height}");
				}
				continue;
			}
			(double Mean, double Bad) tuple = FrameDiff(shotImage.Px, shotImage2.Px, skipCut: false);
			double item = tuple.Mean;
			double item2 = tuple.Bad;
			num2 = Math.Max(num2, item);
			num3 = Math.Max(num3, item2);
			if (!(item <= 2.0) || !(item2 <= 0.01))
			{
				var (num7, num8) = FrameDiff(shotImage.Px, shotImage2.Px, skipCut: true);
				if (num7 <= 2.0 && num8 <= 0.01)
				{
					num5++;
				}
				else if (num4++ == 0)
				{
					list.Add($"кадр {i}: средняя |Δ| {F(item)}, сильных {F(item2 * 100.0)} %");
				}
			}
		}
		if (num4 > 1)
		{
			list.Add($"вне мерки кадров {num4} из {num}");
		}
		if (num6 > 1)
		{
			list.Add($"другой размер у {num6} кадров");
		}
		return (Diffs: list, Summary: $"кадров {num}, худшая средняя {F(num2)}, худших сильных {F(num3 * 100.0)} %" + ((num5 > 0) ? $", край ffdec {num5}" : ""));
	}

	private static bool Near(MinimapPreviewRenderer.Rect a, MinimapPreviewRenderer.Rect b)
	{
		if (Math.Abs(a.X0 - b.X0) < 0.05 && Math.Abs(a.Y0 - b.Y0) < 0.05 && Math.Abs(a.X1 - b.X1) < 0.05)
		{
			return Math.Abs(a.Y1 - b.Y1) < 0.05;
		}
		return false;
	}

	private static string R(MinimapPreviewRenderer.Rect r)
	{
		return $"[{F(r.X0)}, {F(r.Y0)}, {F(r.X1)}, {F(r.Y1)}]";
	}

	private static string F(double v)
	{
		return v.ToString("0.###", CultureInfo.InvariantCulture);
	}

	private static Side CoreSide(JsonElement r, bool firstOnly)
	{
		string text = r.GetProperty("out").GetString() ?? "";
		bool flag = r.TryGetProperty("multi", out var value) && value.ValueKind == JsonValueKind.True;
		int num = ((!r.TryGetProperty("frames", out var value2) || !value2.TryGetInt32(out var value3)) ? 1 : value3);
		List<byte[]> list = new List<byte[]>();
		if (flag)
		{
			int num2 = (firstOnly ? 1 : num);
			for (int i = 0; i < num2; i++)
			{
				list.Add(File.ReadAllBytes(Path.Combine(text, $"f{i:0000}.png")));
			}
		}
		else
		{
			list.Add(File.ReadAllBytes(text));
		}
		JsonElement property = r.GetProperty("canvas");
		MinimapPreviewRenderer.Rect canvas = new MinimapPreviewRenderer.Rect(property.GetProperty("X0").GetDouble(), property.GetProperty("Y0").GetDouble(), property.GetProperty("X1").GetDouble(), property.GetProperty("Y1").GetDouble());
		List<string> notes = ((r.TryGetProperty("notes", out var value4) && value4.ValueKind == JsonValueKind.Array) ? (from x in value4.EnumerateArray()
			select x.GetString() ?? "").ToList() : new List<string>());
		return new Side(list, canvas, notes, !firstOnly && flag);
	}

	private static void Launch(string name, int hp, int ar, long mgMs, Side? mg, string? mgError, Func<string, Dictionary<string, object?>> args, bool firstOnly)
	{
		string label = $"{name} hp={hp} ar={ar}";
		if (Interlocked.Increment(ref _pending) > 12)
		{
			Interlocked.Decrement(ref _pending);
			Write(new HudShadowRecord
			{
				Op = "hud.minimap_shot",
				Name = label,
				Result = "skipped",
				Key = "hud.shot_busy",
				MgMs = mgMs
			});
			return;
		}
		Side mgCmp;
		if ((object)mg == null)
		{
			mgCmp = null;
		}
		else
		{
			mgCmp = (firstOnly ? mg with
			{
				Multi = false
			} : mg);
		}
		Task task = Task.Run(async () =>
		{
			HudShadowRecord rec = new HudShadowRecord
			{
				Op = "hud.minimap_shot",
				Name = label,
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
							mgCoreResult = await core.RunAsync("hud.minimap_shot", args2, null, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
						}
						catch (OperationCanceledException)
						{
							rec.CoreMs = sw.ElapsedMilliseconds;
							rec.Result = "timeout";
							rec.Key = "hud.timeout";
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
						rec.Result = ((mgError != null) ? "both_refused" : "core_refused");
					}
					else if (mgError != null || (object)mgCmp == null)
					{
						rec.Result = "mg_failed";
					}
					else
					{
						Side core2 = CoreSide(mgCoreResult.Result, firstOnly);
						(List<string> Diffs, string Summary) tuple = Compare(mgCmp, core2);
						List<string> item = tuple.Diffs;
						string item2 = tuple.Summary;
						rec.Detail = item2;
						rec.Result = ((item.Count == 0) ? "equal" : "diff");
						if (item.Count > 0)
						{
							rec.Diffs = item;
						}
					}
				}
			}
			catch (Exception ex2)
			{
				rec.Result = "error";
				rec.Key = "hud.exception";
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
				Console.WriteLine("[MgCore] hud.minimap_shot: тень снимка миникарты выключена до конца запуска: " + key + (string.IsNullOrEmpty(detail) ? "" : (" (" + detail + ")")));
			}
			catch
			{
			}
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
		Interlocked.Exchange(ref _pending, 0);
		_rootOverride = root;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		Timeout = TimeSpan.FromMinutes(3.0);
	}
}
