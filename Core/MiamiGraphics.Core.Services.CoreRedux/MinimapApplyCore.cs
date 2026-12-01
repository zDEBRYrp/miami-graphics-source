using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.Armor;
using MiamiGraphics.Core.Services.GunSounds;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed class MinimapApplyCore : IDisposable
{
	public sealed record Img(int Width, int Height, byte[] Rgba)
	{
		public static Img? Of((int Width, int Height, byte[] Rgba)? v)
		{
			if (v.HasValue)
			{
				(int, int, byte[]) valueOrDefault = v.GetValueOrDefault();
				if (valueOrDefault.Item1 > 0 && valueOrDefault.Item2 > 0 && valueOrDefault.Item3 != null)
				{
					return new Img(valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3);
				}
			}
			return null;
		}
	}

	public sealed record Logo(Img? Still, string? GifPath, double? X, double? Y, double W, int Alpha, double Rot);

	public sealed record Kit(string Id, string? Hp, string? Ar, string? HpTrough, string? ArTrough, string? Bg);

	public sealed record Request
	{
		public byte[]? BaseGfx { get; init; }

		public MinimapTweaks? Tweaks { get; init; }

		public Img? Hit { get; init; }

		public string? HitGifPath { get; init; }

		public Img? Arrow { get; init; }

		public Img? Gps { get; init; }

		public Logo? LogoSmall { get; init; }

		public Logo? LogoBig { get; init; }

		public Kit? BarKit { get; init; }

		public Kit? BarBigKit { get; init; }

		public bool BarNoBg { get; init; }

		public IReadOnlyList<int>? Rings { get; init; }

		public IReadOnlyDictionary<string, object?>? Layout { get; init; }

		public MinimapRangeService.Request? Range { get; init; }

		public byte[]? BaseYmt { get; init; }

		public double? Zoom { get; init; }

		public double? ZoomStockEntry { get; init; }

		public byte[]? BaseMeta { get; init; }

		public (string Hp, string Armor)? Colors { get; init; }

		public Img? HitOutline { get; init; }
	}

	public sealed class UndoFailed : Exception
	{
		public UndoFailed()
			: base("откат записи ядра не вышел")
		{
		}
	}

	private sealed class SyncProgress(Action<MgCoreProgress> on) : IMgCoreBlockingProgress, IProgress<MgCoreProgress>
	{
		public void Report(MgCoreProgress value)
		{
			on(value);
		}
	}

	public const string Flag = "minimap_apply";

	public const string Op = "minimap.apply";

	public const string UndoOp = "minimap.undo";

	private static Func<MgCoreLoadResult> _load = CoreReduxDll.Load;

	private static Func<string?> _keys = DefaultKeys;

	internal static Action<MgCoreProgress>? ProgressForTests;

	internal static string? LastUndoError;

	private readonly MgCore _core;

	private readonly string _rpf;

	private readonly string _work;

	private readonly Stopwatch _sw;

	private bool _done;

	public string Journal => JournalFor(_rpf);

	public JsonElement Result { get; private set; }

	public IReadOnlyList<string> GfxPaths => Strings("gfx_paths");

	public IReadOnlyList<string> Paths => Strings("paths");

	public IReadOnlyList<string> Notes => Strings("notes");

	public bool Written
	{
		get
		{
			if (Result.ValueKind == JsonValueKind.Object && Result.TryGetProperty("written", out var value))
			{
				return value.ValueKind == JsonValueKind.True;
			}
			return false;
		}
	}

	public static string JournalFor(string updateRpf)
	{
		return Path.Combine(CoreReduxState.DirFor(updateRpf), "minimap", Path.GetFileName(updateRpf).ToLowerInvariant() + ".minimap.undo");
	}

	private IReadOnlyList<string> Strings(string name)
	{
		if (Result.ValueKind != JsonValueKind.Object || !Result.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return Array.Empty<string>();
		}
		return (from x in value.EnumerateArray()
			where x.ValueKind == JsonValueKind.String
			select x.GetString()).ToList();
	}

	private MinimapApplyCore(MgCore core, string rpf, string work, Stopwatch sw)
	{
		_core = core;
		_rpf = rpf;
		_work = work;
		_sw = sw;
	}

	public static Dictionary<string, object?>? Args(Request q, string rpf, string journal, string keys, string work, out string? refuse)
	{
		refuse = null;
		Dictionary<string, object> dictionary = new Dictionary<string, object>(StringComparer.Ordinal)
		{
			["rpf"] = rpf,
			["journal"] = journal,
			["keys"] = keys,
			["name"] = "update.rpf"
		};
		int n = 0;
		byte[] baseGfx = q.BaseGfx;
		if (baseGfx != null && baseGfx.Length > 0)
		{
			string text = Path.Combine(work, "base_minimap.gfx");
			File.WriteAllBytes(text, baseGfx);
			dictionary["base_gfx"] = text;
		}
		MinimapTweaks tweaks = q.Tweaks;
		if ((object)tweaks != null)
		{
			string text2 = MinimapTweaksKv.ToKv(tweaks);
			if (text2 == null)
			{
				refuse = "minimap.setting_semicolon";
				return null;
			}
			dictionary["settings"] = text2;
			MinimapMarkers minimapMarkers = MinimapMarkerService.Normalize(tweaks.Markers);
			if ((object)minimapMarkers != null)
			{
				string text3 = MinimapTweaksKv.MarkersKv(minimapMarkers);
				if (text3 == null)
				{
					refuse = "minimap.setting_semicolon";
					return null;
				}
				dictionary["markers"] = text3;
				dictionary["presets_dir"] = MinimapMarkerService.PresetCacheDir;
			}
			if (MinimapBlipIconService.Requested(tweaks.Blips))
			{
				MinimapBlipIcons blips = tweaks.Blips;
				if ((object)blips != null)
				{
					dictionary["blips"] = JsonSerializer.SerializeToElement(blips);
				}
			}
			List<string> list = new List<string>();
			PlayerArrowSettings playerArrowSettings = minimapMarkers?.Arrow;
			if ((object)playerArrowSettings != null && playerArrowSettings.Source == "custom")
			{
				string pngPath = playerArrowSettings.PngPath;
				if (pngPath != null && pngPath.Length > 0)
				{
					list.Add(pngPath);
				}
			}
			GroupMarkerSettings groupMarkerSettings = minimapMarkers?.Group;
			if ((object)groupMarkerSettings != null && groupMarkerSettings.Source == "custom")
			{
				string pngPath2 = groupMarkerSettings.PngPath;
				if (pngPath2 != null && pngPath2.Length > 0)
				{
					list.Add(pngPath2);
				}
			}
			List<BlipIconEdit> list2 = tweaks.Blips?.Items;
			if (list2 != null)
			{
				list.AddRange(from i in list2
					where !i.Hidden && !string.IsNullOrWhiteSpace(i.PngPath)
					select i.PngPath);
			}
			Dictionary<string, object> dictionary2 = new Dictionary<string, object>(StringComparer.Ordinal);
			foreach (string item in list.Distinct(StringComparer.Ordinal))
			{
				(int, int, byte[])? tuple = MinimapMarkerService.LoadImage(item, new List<string>());
				if (tuple.HasValue)
				{
					dictionary2[item] = new Dictionary<string, object>
					{
						["rgba"] = Raw(new Img(tuple.Value.Item1, tuple.Value.Item2, tuple.Value.Item3)),
						["width"] = tuple.Value.Item1,
						["height"] = tuple.Value.Item2
					};
				}
			}
			if (dictionary2.Count > 16)
			{
				refuse = "minimap_apply.too_many_images";
				return null;
			}
			if (dictionary2.Count > 0)
			{
				dictionary["images"] = dictionary2;
			}
			if (MinimapOwnFont.IsOwn(tweaks.DigitsFont))
			{
				refuse = "minimap_apply.own_font";
				return null;
			}
			if (!string.IsNullOrWhiteSpace(tweaks.DigitsFont) || !string.IsNullOrWhiteSpace(tweaks.CustomText))
			{
				string text4 = MinimapPartsCore.FontsDir();
				if (text4 == null)
				{
					refuse = "minimap_apply.fonts_dir";
					return null;
				}
				dictionary["fonts_dir"] = text4;
			}
		}
		string hitGifPath = q.HitGifPath;
		if (hitGifPath != null && hitGifPath.Length > 0)
		{
			dictionary["hit_image"] = hitGifPath;
		}
		else
		{
			Img hit = q.Hit;
			if ((object)hit != null)
			{
				dictionary["hit_image"] = Png(hit);
			}
		}
		Img arrow = q.Arrow;
		if ((object)arrow != null)
		{
			dictionary["arrow_image"] = Png(arrow);
		}
		Img gps = q.Gps;
		if ((object)gps != null)
		{
			dictionary["gps_image"] = Png(gps);
		}
		(string, Logo)[] array = new (string, Logo)[2]
		{
			("logo", q.LogoSmall),
			("logo_big", q.LogoBig)
		};
		double? x;
		for (int num = 0; num < array.Length; num++)
		{
			var (key, logo) = array[num];
			if ((object)logo == null)
			{
				continue;
			}
			string gifPath = logo.GifPath;
			object obj;
			if (gifPath == null || gifPath.Length <= 0)
			{
				Img still = logo.Still;
				obj = (((object)still != null) ? Png(still) : null);
			}
			else
			{
				obj = gifPath;
			}
			string text5 = (string)obj;
			if (text5 != null)
			{
				Dictionary<string, object> dictionary3 = new Dictionary<string, object>
				{
					["path"] = text5,
					["w"] = logo.W,
					["alpha"] = logo.Alpha,
					["rot"] = logo.Rot
				};
				x = logo.X;
				if (x.HasValue)
				{
					double valueOrDefault = x.GetValueOrDefault();
					dictionary3["x"] = valueOrDefault;
				}
				x = logo.Y;
				if (x.HasValue)
				{
					double valueOrDefault2 = x.GetValueOrDefault();
					dictionary3["y"] = valueOrDefault2;
				}
				dictionary[key] = dictionary3;
			}
		}
		string text6 = null;
		(string, Kit)[] array2 = new (string, Kit)[2]
		{
			("bar_kit", q.BarKit),
			("bar_big_kit", q.BarBigKit)
		};
		for (int num = 0; num < array2.Length; num++)
		{
			var (key2, kit) = array2[num];
			if ((object)kit != null)
			{
				string text7 = MinimapBuilderService.KitsDirOf(kit.Id);
				if (text7 == null)
				{
					refuse = "minimap_apply.kits_dir";
					return null;
				}
				if (text6 != null && !string.Equals(text6, text7, StringComparison.OrdinalIgnoreCase))
				{
					refuse = "minimap_apply.kits_dir";
					return null;
				}
				text6 = text7;
				dictionary[key2] = new Dictionary<string, object>
				{
					["id"] = kit.Id,
					["hp"] = kit.Hp,
					["ar"] = kit.Ar,
					["hp_trough"] = kit.HpTrough,
					["ar_trough"] = kit.ArTrough,
					["bg"] = kit.Bg
				};
			}
		}
		if (text6 != null)
		{
			dictionary["kits_dir"] = text6;
		}
		if (q.BarNoBg)
		{
			dictionary["bar_no_bg"] = true;
		}
		IReadOnlyList<int> rings = q.Rings;
		if (rings != null && rings.Count > 0)
		{
			dictionary["rings"] = rings.ToArray();
		}
		IReadOnlyDictionary<string, object> layout = q.Layout;
		if (layout != null)
		{
			dictionary["layout"] = layout;
		}
		MinimapRangeService.Request range = q.Range;
		if ((object)range != null)
		{
			Dictionary<string, object> dictionary4 = new Dictionary<string, object>
			{
				["on_foot"] = range.OnFoot,
				["in_vehicle"] = range.InVehicle,
				["parachute"] = range.Parachute
			};
			bool? speedZoom = range.SpeedZoom;
			if (speedZoom.HasValue)
			{
				bool valueOrDefault3 = speedZoom == true;
				dictionary4["speed_zoom"] = valueOrDefault3;
			}
			x = range.VehicleTilt;
			if (x.HasValue)
			{
				double valueOrDefault4 = x.GetValueOrDefault();
				dictionary4["vehicle_tilt"] = valueOrDefault4;
			}
			dictionary["range"] = dictionary4;
			byte[] baseYmt = q.BaseYmt;
			if (baseYmt != null && baseYmt.Length > 0)
			{
				string text8 = Path.Combine(work, "base_minimap.ymt");
				File.WriteAllBytes(text8, baseYmt);
				dictionary["base_ymt"] = text8;
			}
		}
		x = q.Zoom;
		if (x.HasValue)
		{
			double valueOrDefault5 = x.GetValueOrDefault();
			dictionary["zoom"] = valueOrDefault5;
			x = q.ZoomStockEntry;
			if (x.HasValue)
			{
				double valueOrDefault6 = x.GetValueOrDefault();
				dictionary["zoom_stock_entry"] = valueOrDefault6;
			}
			byte[] baseMeta = q.BaseMeta;
			if (baseMeta != null && baseMeta.Length > 0)
			{
				string text9 = Path.Combine(work, "base_mapzoomdata.meta");
				File.WriteAllBytes(text9, baseMeta);
				dictionary["base_meta"] = text9;
			}
		}
		(string, string)? colors = q.Colors;
		if (colors.HasValue)
		{
			(string, string) valueOrDefault7 = colors.GetValueOrDefault();
			dictionary["colors"] = new Dictionary<string, object>
			{
				["hp"] = valueOrDefault7.Item1,
				["armor"] = valueOrDefault7.Item2
			};
		}
		Img hitOutline = q.HitOutline;
		if ((object)hitOutline != null)
		{
			dictionary["hit_outline"] = new Dictionary<string, object>
			{
				["rgba"] = Raw(hitOutline),
				["width"] = hitOutline.Width,
				["height"] = hitOutline.Height
			};
		}
		return dictionary;
		string Png(Img i)
		{
			string text10 = Path.Combine(work, $"img{n++}.png");
			File.WriteAllBytes(text10, PedPreviewGlbWriter.EncodePng(i.Rgba, i.Width, i.Height));
			return text10;
		}
		string Raw(Img i)
		{
			string text10 = Path.Combine(work, $"img{n++}.rgba");
			File.WriteAllBytes(text10, i.Rgba);
			return text10;
		}
	}

	public static string? RecoverPending(string updateRpf)
	{
		string text = JournalFor(updateRpf);
		if (File.Exists(text + ".ok"))
		{
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
				File.Delete(text + ".ok");
			}
			catch
			{
			}
			return "nothing";
		}
		if (!File.Exists(text))
		{
			return "nothing";
		}
		try
		{
			MgCore core = _load().Core;
			if (core == null)
			{
				return null;
			}
			return (Undo(core, updateRpf, text) == null) ? "rolled_back" : null;
		}
		catch
		{
			return null;
		}
	}

	public static MinimapApplyCore? TryApply(string updateRpf, Request q, IReadOnlyCollection<string>? mustCover = null, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			if (!CorePrimary.On("minimap_apply"))
			{
				return null;
			}
		}
		catch
		{
			return null;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		string text = "error";
		string text2 = "minimap_apply.exception";
		string coreMessage = null;
		string text3 = Path.Combine(Path.GetTempPath(), "mg_minimap_apply_" + Guid.NewGuid().ToString("N").Substring(0, 12));
		MgCore mgCore = null;
		string text4 = JournalFor(updateRpf);
		try
		{
			MgCoreLoadResult mgCoreLoadResult = _load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				text = "unavailable";
				text2 = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				coreMessage = mgCoreLoadResult.Message;
				return null;
			}
			mgCore = core;
			if (RecoverPending(updateRpf) == null)
			{
				text = "refused";
				text2 = "minimap_apply.recover";
				return null;
			}
			string text5 = _keys();
			if (text5 == null)
			{
				text = "refused";
				text2 = "minimap_apply.no_keys";
				return null;
			}
			Directory.CreateDirectory(text3);
			Directory.CreateDirectory(Path.GetDirectoryName(text4));
			Dictionary<string, object> dictionary = Args(q, Path.GetFullPath(updateRpf), text4, text5, text3, out string refuse);
			if (dictionary == null)
			{
				text = "refused";
				text2 = refuse;
				return null;
			}
			Action<MgCoreProgress> progressForTests = ProgressForTests;
			SyncProgress progress = ((progressForTests != null) ? new SyncProgress(progressForTests) : null);
			MgCoreResult mgCoreResult;
			try
			{
				mgCoreResult = mgCore.RunAsync("minimap.apply", dictionary, progress, ct).GetAwaiter().GetResult();
			}
			catch (OperationCanceledException)
			{
				mgCoreResult = MgCoreResult.Failure(100, "minimap_apply.cancelled", "отмена");
			}
			if (!mgCoreResult.Ok)
			{
				text = "refused";
				text2 = mgCoreResult.Error?.Key ?? $"core.code_{mgCoreResult.Code}";
				coreMessage = mgCoreResult.Error?.Message;
				if (!Recover(mgCore, updateRpf, text4))
				{
					text2 += "+recover_failed";
					throw new UndoFailed();
				}
				return null;
			}
			MinimapApplyCore minimapApplyCore = new MinimapApplyCore(mgCore, updateRpf, text3, stopwatch)
			{
				Result = mgCoreResult.Result.Clone()
			};
			bool written = minimapApplyCore.Written;
			text3 = "";
			if (!written)
			{
				minimapApplyCore._done = true;
				minimapApplyCore.Cleanup();
				text = "core";
				text2 = null;
				return minimapApplyCore;
			}
			IReadOnlyList<string> gfxPaths = minimapApplyCore.GfxPaths;
			if (gfxPaths.Count == 0 && GfxWanted(q))
			{
				text = "";
				minimapApplyCore.Rollback("minimap_apply.no_copies");
				return null;
			}
			if (mustCover != null && mustCover.Count > 0)
			{
				HashSet<string> have = new HashSet<string>(gfxPaths.Select(Norm), StringComparer.OrdinalIgnoreCase);
				List<string> list = mustCover.Where((string p) => !have.Contains(Norm(p))).ToList();
				if (list.Count > 0)
				{
					text = "";
					minimapApplyCore.Rollback("minimap_apply.copies_missing", string.Join(", ", list));
					return null;
				}
			}
			text = "";
			return minimapApplyCore;
		}
		catch (UndoFailed)
		{
			throw;
		}
		catch (Exception ex2)
		{
			text = "error";
			text2 = "minimap_apply.exception";
			coreMessage = ex2.GetType().Name;
			if (mgCore != null)
			{
				Undo(mgCore, updateRpf, text4);
			}
			return null;
		}
		finally
		{
			if (text3.Length > 0)
			{
				try
				{
					Directory.Delete(text3, recursive: true);
				}
				catch
				{
				}
			}
			if (text.Length > 0)
			{
				CorePrimary.Log("minimap_apply", "minimap.apply", text, text2, stopwatch.ElapsedMilliseconds, null, coreMessage);
			}
		}
	}

	private static bool GfxWanted(Request q)
	{
		if (q.BaseGfx == null && (object)q.Tweaks == null && (object)q.Hit == null && q.HitGifPath == null && (object)q.Arrow == null && (object)q.Gps == null && (object)q.LogoSmall == null && (object)q.LogoBig == null && (object)q.BarKit == null && (object)q.BarBigKit == null && !q.BarNoBg)
		{
			IReadOnlyList<int> rings = q.Rings;
			if ((rings == null || rings.Count <= 0) && !q.Colors.HasValue)
			{
				return (object)q.HitOutline != null;
			}
		}
		return true;
	}

	private static string Norm(string p)
	{
		return p.Replace('\\', '/').TrimStart('/');
	}

	public void Commit()
	{
		if (!_done)
		{
			_done = true;
			CoreJournalRecovery.Confirm(Journal);
			Cleanup();
			CorePrimary.Log("minimap_apply", "minimap.apply", "core", null, _sw.ElapsedMilliseconds);
		}
	}

	public bool Rollback(string key = "minimap_apply.verify", string? detail = null)
	{
		if (_done)
		{
			return true;
		}
		_done = true;
		string text = Undo(_core, _rpf, Journal);
		Cleanup();
		CorePrimary.Log("minimap_apply", "minimap.apply", "refused", (text == null) ? key : (key + "+undo_failed"), _sw.ElapsedMilliseconds, null, detail ?? text);
		return text == null;
	}

	public void Dispose()
	{
		if (!_done)
		{
			Rollback("minimap_apply.aborted");
		}
	}

	private void Cleanup()
	{
		try
		{
			if (Directory.Exists(_work))
			{
				Directory.Delete(_work, recursive: true);
			}
		}
		catch
		{
		}
	}

	internal static string? Undo(MgCore core, string rpf, string journal)
	{
		if (!File.Exists(journal))
		{
			return null;
		}
		string text;
		try
		{
			MgCoreResult result = core.RunAsync("minimap.undo", new Dictionary<string, object>
			{
				["rpf"] = rpf,
				["journal"] = journal
			}).GetAwaiter().GetResult();
			if (result.Ok)
			{
				text = null;
			}
			else
			{
				MgCoreResult result2 = core.RpfRecover(rpf, journal).GetAwaiter().GetResult();
				text = (result2.Ok ? null : ((result.Error?.Key ?? "undo") + " / " + (result2.Error?.Key ?? "recover")));
			}
		}
		catch (Exception ex)
		{
			text = ex.GetType().Name;
		}
		if (text == null)
		{
			try
			{
				File.Delete(journal);
			}
			catch
			{
			}
		}
		else
		{
			LastUndoError = text;
		}
		return text;
	}

	private static bool Recover(MgCore core, string rpf, string journal)
	{
		if (!File.Exists(journal))
		{
			return true;
		}
		try
		{
			MgCoreResult result = core.RpfRecover(rpf, journal).GetAwaiter().GetResult();
			if (!result.Ok)
			{
				LastUndoError = "recover " + result.Error?.Key;
				return false;
			}
			try
			{
				File.Delete(journal);
			}
			catch
			{
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static string? DefaultKeys()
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

	internal static void ResetForTests(Func<MgCoreLoadResult>? load = null, Func<string?>? keys = null)
	{
		ProgressForTests = null;
		LastUndoError = null;
		_load = load ?? new Func<MgCoreLoadResult>(CoreReduxDll.Load);
		_keys = keys ?? new Func<string>(DefaultKeys);
	}
}
