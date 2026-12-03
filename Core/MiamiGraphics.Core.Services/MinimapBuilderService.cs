using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public class MinimapBuilderService
{
	private sealed record ToolRun(int ExitCode, string Error);

	public static readonly string[] DefaultTargetPaths = new string[2] { "x64/patch/data/cdimages/scaleform_minimap.rpf/minimap.gfx", "x64/data/cdimages/scaleform_minimap.rpf/minimap.gfx" };

	public static readonly string[] RpfNameHints = new string[2] { "minimap", "scaleform" };

	internal static Func<string, string?> KitsDirOf = (string id) =>
	{
		string path = ResolveAdditionalsFile("minimap", "barkits", id, "kit.json");
		return (!File.Exists(path)) ? null : Path.GetDirectoryName(Path.GetDirectoryName(path));
	};

	internal static Func<byte[], MinimapTweaks, (byte[]? Bytes, bool Changed)> ScriptViaCore { get; set; } = DefaultScriptViaCore;

	public MinimapCustomizeResult Customize(string patchRootDirectory, DiffManifest manifest, string gtaRootPath, byte healthR, byte healthG, byte healthB, byte armourR, byte armourG, byte armourB, string? customHitmarkerPath, string? javaExePath = null, string? ffdecJarPath = null, string? swfmillExePath = null, MinimapTweaks? tweaks = null, bool applyColors = true, (int Width, int Height, byte[] Rgba)? hitImage = null, IReadOnlyList<int>? rangeRingsMeters = null, (int Width, int Height, byte[] Rgba)? arrowImage = null, (int Width, int Height, byte[] Rgba)? gpsImage = null, MinimapLogoSpec? logo = null, MinimapBarKit? barKit = null, bool barNoBg = false, MinimapBarKit? barBigKit = null, MinimapLogoSpec? logoBig = null, MinimapHitFrames? hitFrames = null, MinimapJavaSource? javaSource = null)
	{
		if (hitImage.HasValue)
		{
			(int, int, byte[]) valueOrDefault = hitImage.GetValueOrDefault();
			if (valueOrDefault.Item1 > 0 && valueOrDefault.Item2 > 0 && (object)tweaks != null)
			{
				tweaks = tweaks with
				{
					HitNoRedTint = true,
					HitArtBaked = true
				};
			}
		}
		string ffdecJar = PinTool(ffdecJarPath, ResolveAdditionalsFile("minimap", "ffdec.jar"), "ffdec.jar");
		MinimapJavaSource java = javaSource ?? MinimapJavaSource.Fixed(javaExePath);
		string swfmillExe = PinTool(swfmillExePath, ResolveAdditionalsFile("minimap", "swfmill.exe"), "swfmill");
		List<PatchWorkspaceFile> list = PatchCustomizationSupport.FindExistingFiles(patchRootDirectory, manifest, "minimap.gfx");
		if (list.Count == 0)
		{
			Console.WriteLine("[MinimapBuilder] minimap.gfx не найден в патче. Ищем оригинал в update.rpf (content.xml → вложенные rpf → дефолт)...");
			list.AddRange(PatchCustomizationSupport.EnsureOriginalsImported(patchRootDirectory, manifest, gtaRootPath, "minimap.gfx", DefaultTargetPaths, RpfNameHints));
		}
		int num = 0;
		foreach (PatchWorkspaceFile item in list)
		{
			Console.WriteLine("[MinimapBuilder] Патчим: " + item.TargetPath);
			if (PatchMinimapFile(item.PhysicalPath, healthR, healthG, healthB, armourR, armourG, armourB, customHitmarkerPath, ffdecJar, java, swfmillExe, tweaks, applyColors, hitImage, arrowImage, gpsImage, logo, barKit, barNoBg, barBigKit, logoBig, hitFrames))
			{
				num++;
			}
			if (rangeRingsMeters != null && rangeRingsMeters.Count > 0)
			{
				try
				{
					Console.WriteLine(MinimapRangeRingsService.Apply(item.PhysicalPath, rangeRingsMeters) ? ("[MinimapBuilder] Круги дальности нанесены (" + string.Join(",", rangeRingsMeters) + " м).") : "[MinimapBuilder] Круги дальности не легли на эту миникарту - пропущено.");
				}
				catch (Exception ex)
				{
					Console.WriteLine("[MinimapBuilder] Круги дальности не нанесены: " + ex.Message);
				}
			}
			PatchCustomizationSupport.UpsertPatchAction(manifest, patchRootDirectory, item);
		}
		PatchCustomizationSupport.RecalculateTotalPatchSize(manifest);
		return new MinimapCustomizeResult(list.Count, num);
	}

	public static byte[]? ApplyTweaksToGfxBytes(byte[] gfxBytes, MinimapTweaks tweaks, string javaExe, string ffdecJar, out string? error, out bool alreadyTweaked, out string? hitNote, (int Width, int Height, byte[] Rgba)? hitImage = null, (int Width, int Height, byte[] Rgba)? arrowImage = null, (int Width, int Height, byte[] Rgba)? gpsImage = null, MinimapLogoSpec? logo = null, MinimapBarKit? barKit = null, bool barNoBg = false, MinimapBarKit? barBigKit = null, MinimapLogoSpec? logoBig = null, MinimapHitFrames? hitFrames = null)
	{
		return ApplyTweaksToGfxBytes(gfxBytes, tweaks, MinimapJavaSource.Fixed(javaExe), ffdecJar, out error, out alreadyTweaked, out hitNote, hitImage, arrowImage, gpsImage, logo, barKit, barNoBg, barBigKit, logoBig, hitFrames);
	}

	public static byte[]? ApplyTweaksToGfxBytes(byte[] gfxBytes, MinimapTweaks tweaks, MinimapJavaSource java, string ffdecJar, out string? error, out bool alreadyTweaked, out string? hitNote, (int Width, int Height, byte[] Rgba)? hitImage = null, (int Width, int Height, byte[] Rgba)? arrowImage = null, (int Width, int Height, byte[] Rgba)? gpsImage = null, MinimapLogoSpec? logo = null, MinimapBarKit? barKit = null, bool barNoBg = false, MinimapBarKit? barBigKit = null, MinimapLogoSpec? logoBig = null, MinimapHitFrames? hitFrames = null)
	{
		error = null;
		alreadyTweaked = false;
		hitNote = null;
		ffdecJar = PinTool(ffdecJar, ResolveAdditionalsFile("minimap", "ffdec.jar"), "ffdec.jar");
		if (gfxBytes == null || gfxBytes.Length < 1000)
		{
			error = Loc.T("error.minimapGfxEmpty");
			return null;
		}
		if (gfxBytes[0] != 71 || gfxBytes[1] != 70 || gfxBytes[2] != 88)
		{
			error = Loc.T("error.minimapGfxCompressed");
			return null;
		}
		Console.WriteLine("[Минимапа] Графика: " + MinimapTextureCheck.Describe(gfxBytes));
		int num;
		if (hitImage.HasValue)
		{
			(int, int, byte[]) valueOrDefault = hitImage.GetValueOrDefault();
			if (valueOrDefault.Item1 > 0 && valueOrDefault.Item2 > 0)
			{
				num = ((valueOrDefault.Item3 != null) ? 1 : 0);
				goto IL_00bb;
			}
		}
		num = 0;
		goto IL_00bb;
		IL_01ca:
		int num2;
		bool flag = (byte)num2 != 0;
		bool flag2 = (((object)barKit != null) | barNoBg) || (object)barBigKit != null || (tweaks.BarBigOwn && tweaks.BarBigNoBg);
		string text = Path.Combine(Path.GetTempPath(), "MinimapTweaks_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		bool flag4;
		bool flag5;
		bool flag6;
		bool hitFieldsOnly;
		try
		{
			bool flag3 = ((flag4 || tweaks.HideNorth) | flag5 | flag6 | flag | flag2) || MinimapBarIconService.Requested(tweaks) || MinimapBorderService.Requested(tweaks) || MinimapMarkerService.Requested(tweaks.Markers) || MinimapBlipIconService.Requested(tweaks.Blips);
			var (array, flag7) = ScriptViaCore(gfxBytes, tweaks);
			byte[] array2;
			if (array != null)
			{
				if (!flag7 && !flag3)
				{
					error = Loc.T("error.minimapNoTweakApplied");
					return null;
				}
				if (flag7)
				{
					Console.WriteLine("[MinimapTweaks] Скрипт - ядром (minimap.tweaks), без ffdec.");
				}
				array2 = array;
			}
			else
			{
				string path = Path.Combine(text, "t.swf");
				byte[] array3 = (byte[])gfxBytes.Clone();
				array3[0] = 70;
				array3[1] = 87;
				array3[2] = 83;
				File.WriteAllBytes(path, array3);
				string text2 = Path.Combine(text, "scripts");
				Directory.CreateDirectory(text2);
				string path2;
				using (SHA256 sHA = SHA256.Create())
				{
					path2 = Convert.ToHexString(sHA.ComputeHash(gfxBytes)).Substring(0, 16);
				}
				string text3 = Path.Combine(AppDataRoot.Dir("ffdec_minimap_as"), path2);
				string text4 = null;
				try
				{
					if (Directory.Exists(text3))
					{
						string text5 = Directory.GetFiles(text3, "MINIMAP.as", SearchOption.AllDirectories).FirstOrDefault();
						if (text5 != null)
						{
							string relativePath = Path.GetRelativePath(text3, text5);
							text4 = Path.Combine(text2, relativePath);
							Directory.CreateDirectory(Path.GetDirectoryName(text4));
							File.Copy(text5, text4, overwrite: true);
						}
					}
				}
				catch
				{
					text4 = null;
				}
				if (text4 == null)
				{
					ToolRun toolRun = RunProcessChecked(java.Get(JavaPin), $"-XX:TieredStopAtLevel=1 -jar {Q(ffdecJar)} -export script {Q(text2)} {Q(path)}");
					text4 = Directory.GetFiles(text2, "MINIMAP.as", SearchOption.AllDirectories).FirstOrDefault();
					if (text4 == null)
					{
						error = ((toolRun.Error.Length > 0) ? Loc.T("error.minimapExportFailed", ("reason", toolRun.Error)) : Loc.T("error.minimapAsNotFound"));
						return null;
					}
					try
					{
						string relativePath2 = Path.GetRelativePath(text2, text4);
						string text6 = Path.Combine(text3, relativePath2);
						Directory.CreateDirectory(Path.GetDirectoryName(text6));
						File.Copy(text4, text6, overwrite: true);
					}
					catch (Exception ex)
					{
						Console.WriteLine($"[MinimapTweaks] Кэш AS не записан ({ex.GetType().Name}: {ex.Message}) - не страшно, но экспорт не ускорится.");
					}
					string[] files = Directory.GetFiles(text2, "*.as", SearchOption.AllDirectories);
					foreach (string text7 in files)
					{
						if (!string.Equals(text7, text4, StringComparison.OrdinalIgnoreCase))
						{
							try
							{
								File.Delete(text7);
							}
							catch
							{
							}
						}
					}
				}
				string asText = File.ReadAllText(text4);
				if (MinimapScriptTweaksService.AlreadyTweaked(asText))
				{
					alreadyTweaked = true;
					error = Loc.T("error.minimapAlreadyTweaked");
					return null;
				}
				List<string> list = new List<string>();
				asText = MinimapScriptTweaksService.Apply(asText, tweaks, list, out var changed);
				foreach (string item in list)
				{
					Console.WriteLine("[MinimapTweaks] " + item);
				}
				if (!changed && !flag3)
				{
					error = Loc.T("error.minimapNoTweakApplied");
					return null;
				}
				if (changed)
				{
					string fileName = java.Get(JavaPin);
					HudCoreShadow.Ticket t = HudCoreShadow.StartMinimapTweaks(gfxBytes, tweaks);
					Stopwatch stopwatch = Stopwatch.StartNew();
					File.WriteAllText(text4, asText);
					string path3 = Path.Combine(text, "out.swf");
					RunProcess(fileName, $"-XX:TieredStopAtLevel=1 -jar {Q(ffdecJar)} -importScript {Q(path)} {Q(path3)} {Q(text2)}");
					if (!File.Exists(path3))
					{
						HudCoreShadow.Finish(t, null, "ffdec importScript: нет файла", stopwatch.ElapsedMilliseconds);
						error = Loc.T("error.ffdecImportScriptNoFile");
						return null;
					}
					array2 = File.ReadAllBytes(path3);
					if (array2.Length < 10000)
					{
						error = Loc.T("error.builtGfxTooSmall", ("bytes", array2.Length));
						return null;
					}
					array2[0] = 71;
					array2[1] = 70;
					array2[2] = 88;
					HudCoreShadow.Finish(t, array2.ToArray(), null, stopwatch.ElapsedMilliseconds);
				}
				else
				{
					array2 = (byte[])gfxBytes.Clone();
				}
			}
			array2 = ApplyBinarySplices(array2, tweaks, hitImage, arrowImage, gpsImage, text, java, ffdecJar, out hitNote, logo, barKit, barNoBg, barBigKit, logoBig, hitFrames, hitFieldsOnly);
			if ((object)tweaks != null)
			{
				List<string> list2 = new List<string>();
				array2 = ApplyFonts(array2, tweaks.DigitsFont, tweaks.CustomText, list2);
				foreach (string item2 in list2)
				{
					Console.WriteLine(item2);
				}
			}
			return array2;
		}
		catch (MinimapJavaUnavailableException ex2)
		{
			error = ex2.Message;
			return null;
		}
		catch (Exception ex3)
		{
			error = ex3.GetType().Name + ": " + ex3.Message;
			return null;
		}
		finally
		{
			TryDeleteDirectory(text);
		}
		IL_018c:
		int num3;
		flag6 = (byte)num3 != 0;
		if ((object)logo != null)
		{
			IReadOnlyList<(int, int, byte[])> frames = logo.Frames;
			if (frames != null && frames.Count > 0)
			{
				num2 = 1;
				goto IL_01ca;
			}
		}
		if ((object)logoBig != null)
		{
			IReadOnlyList<(int, int, byte[])> frames = logoBig.Frames;
			if (frames != null)
			{
				num2 = ((frames.Count > 0) ? 1 : 0);
				goto IL_01ca;
			}
		}
		num2 = 0;
		goto IL_01ca;
		IL_0155:
		int num4;
		flag5 = (byte)num4 != 0;
		if (gpsImage.HasValue)
		{
			(int, int, byte[]) valueOrDefault2 = gpsImage.GetValueOrDefault();
			if (valueOrDefault2.Item1 > 0 && valueOrDefault2.Item2 > 0)
			{
				num3 = ((valueOrDefault2.Item3 != null) ? 1 : 0);
				goto IL_018c;
			}
		}
		num3 = 0;
		goto IL_018c;
		IL_00bb:
		flag4 = (byte)num != 0;
		hitFieldsOnly = false;
		if (!flag4)
		{
			int? hitAlpha = tweaks.HitAlpha;
			if ((!hitAlpha.HasValue || hitAlpha.GetValueOrDefault() != 0) && MinimapHitBitmapService.FieldHitIds(gfxBytes).Count > 0)
			{
				hitImage = MinimapHitBitmapService.StockFlashImage();
				hitFrames = null;
				flag4 = (hitFieldsOnly = true);
				Console.WriteLine("[MinimapTweaks] У основы вместо клипа вспышки поле автора (цифра HP) - ставлю стоковую вспышку, как в превью.");
			}
		}
		if (flag4)
		{
			tweaks = tweaks with
			{
				HitNoRedTint = true,
				HitArtBaked = true
			};
		}
		if (arrowImage.HasValue)
		{
			(int, int, byte[]) valueOrDefault3 = arrowImage.GetValueOrDefault();
			if (valueOrDefault3.Item1 > 0 && valueOrDefault3.Item2 > 0)
			{
				num4 = ((valueOrDefault3.Item3 != null) ? 1 : 0);
				goto IL_0155;
			}
		}
		num4 = 0;
		goto IL_0155;
	}

	internal static (byte[]? Bytes, bool Changed) DefaultScriptViaCore(byte[] gfx, MinimapTweaks tweaks)
	{
		bool changed;
		return (Bytes: HudCoreShadow.TryMinimapTweaksPrimary(gfx, tweaks, out changed), Changed: changed);
	}

	private static string JavaPin(string? given)
	{
		return PinTool(given, ResolveBundledJava(), "java");
	}

	internal static byte[] ApplyBinarySplices(byte[] result, MinimapTweaks tweaks, (int Width, int Height, byte[] Rgba)? hitImage, (int Width, int Height, byte[] Rgba)? arrowImage, (int Width, int Height, byte[] Rgba)? gpsImage, string tempDir, string javaExe, string ffdecJar, out string? hitNote, MinimapLogoSpec? logo = null, MinimapBarKit? barKit = null, bool barNoBg = false, MinimapBarKit? barBigKit = null, MinimapLogoSpec? logoBig = null, MinimapHitFrames? hitFrames = null, bool hitFieldsOnly = false)
	{
		return ApplyBinarySplices(result, tweaks, hitImage, arrowImage, gpsImage, tempDir, MinimapJavaSource.Fixed(javaExe), ffdecJar, out hitNote, logo, barKit, barNoBg, barBigKit, logoBig, hitFrames, hitFieldsOnly);
	}

	internal static byte[] ApplyBinarySplices(byte[] result, MinimapTweaks tweaks, (int Width, int Height, byte[] Rgba)? hitImage, (int Width, int Height, byte[] Rgba)? arrowImage, (int Width, int Height, byte[] Rgba)? gpsImage, string tempDir, MinimapJavaSource java, string ffdecJar, out string? hitNote, MinimapLogoSpec? logo = null, MinimapBarKit? barKit = null, bool barNoBg = false, MinimapBarKit? barBigKit = null, MinimapLogoSpec? logoBig = null, MinimapHitFrames? hitFrames = null, bool hitFieldsOnly = false)
	{
		hitNote = null;
		bool flag = tweaks?.BarBigOwn ?? false;
		bool flag2 = (flag ? tweaks.BarBigNoBg : barNoBg);
		bool flag3 = ((object)barKit != null) | barNoBg;
		if (flag3)
		{
			MinimapPartsCore.Call call = MinimapPartsCore.Run("shadow", MinimapPartsCore.Input.Gfx, result, new Dictionary<string, object>
			{
				["small"] = true,
				["big"] = false,
				["drop_big_shadow"] = false,
				["drop_small_shadow"] = true
			});
			byte[] array;
			string error;
			int wrapped;
			if (call.Done)
			{
				array = call.Bytes;
				error = null;
				wrapped = call.Int("wrapped");
			}
			else
			{
				array = MinimapBarShadowService.WrapShadow(result, out error, out wrapped, small: true, big: false, dropBigShadow: false, dropSmallShadow: true);
				call.Finish(array, error);
			}
			if (array != null)
			{
				result = array;
			}
			string? value;
			if (array == null)
			{
				value = "[MinimapTweaks] Подложка обычной миникарты не убрана: " + error + ".";
			}
			else
			{
				value = ((wrapped > 0) ? "[MinimapTweaks] Подложка обычной миникарты убрана (шаблон / без фона)." : "[MinimapTweaks] Подложки у обычной миникарты нет - убирать нечего.");
			}
			Console.WriteLine(value);
		}
		if ((((object)barKit != null) | barNoBg) || (flag && (((object)barBigKit != null) | flag2)))
		{
			MinimapPartsCore.Call call2 = CoreKit(result, barKit, barNoBg, flag, barBigKit, flag2);
			byte[] array2;
			string error2;
			if (call2.Done)
			{
				array2 = call2.Bytes;
				error2 = null;
			}
			else
			{
				array2 = MinimapBarKitService.Apply(result, barKit, barNoBg, flag, barBigKit, flag2, out error2);
				call2.Finish((error2 == null) ? array2 : null, error2);
			}
			if (array2 != null && error2 == null)
			{
				result = array2;
				Console.WriteLine($"[MinimapTweaks] Полоска: {(((object)barKit != null) ? ("шаблон " + barKit.Id) : "своя")}{(barNoBg ? ", без фона" : "")}{(flag ? ("; увеличенная - " + (((object)barBigKit != null) ? ("шаблон " + barBigKit.Id) : "своя")) : "")}.");
			}
			else
			{
				string text = Loc.T("misc.blipNotReplaced", ("what", Loc.T("misc.minimapBarKit")), ("reason", error2 ?? Loc.T("misc.reasonUnknown")));
				hitNote = ((hitNote == null) ? text : (hitNote + "; " + text));
				Console.WriteLine("[MinimapTweaks] Шаблон полоски НЕ лёг: " + (error2 ?? "неизвестная причина") + ".");
			}
		}
		if ((object)tweaks != null && MinimapBarFxService.Requested(tweaks))
		{
			List<string> list = new List<string>();
			string text2 = MinimapPartsCore.Settings(tweaks);
			MinimapPartsCore.Call call3 = MinimapPartsCore.Run("bar_fx", MinimapPartsCore.Input.Gfx, (text2 == null) ? null : result, new Dictionary<string, object> { ["settings"] = text2 });
			byte[] array3;
			string error3;
			int groups;
			if (call3.Done)
			{
				array3 = call3.Bytes;
				error3 = null;
				groups = call3.Int("groups");
				list.AddRange(call3.Notes());
			}
			else
			{
				array3 = MinimapBarFxService.Apply(result, tweaks, out error3, out groups, list);
				call3.Finish((error3 == null) ? array3 : null, error3);
			}
			string? text3;
			if (!MinimapScriptTweaksService.BarSplitRequested(tweaks))
			{
				string barPosition = tweaks.BarPosition;
				string obj = ((barPosition != null && !barPosition.Equals("default", StringComparison.OrdinalIgnoreCase)) ? (" (" + barPosition + ")") : "");
				string barLayout = tweaks.BarLayout;
				text3 = "стандартная" + obj + ((barLayout != null) ? (", " + barLayout + " без мест полос") : "");
			}
			else
			{
				text3 = tweaks.BarLayout;
			}
			string value2 = text3;
			if (array3 != null && error3 == null)
			{
				result = array3;
				Console.WriteLine($"[MinimapTweaks] Анимация полос: HP {tweaks.BarHpFx ?? "-"}, броня {tweaks.BarArFx ?? "-"}, раскладка {value2} (групп: {groups}).");
			}
			else
			{
				Console.WriteLine($"[MinimapTweaks] Анимация полос НЕ легла (раскладка {value2}): {error3 ?? "неизвестная причина"}.");
			}
			foreach (string item in list)
			{
				Console.WriteLine("[MinimapTweaks] " + item);
			}
		}
		if ((object)tweaks != null && MinimapBarIconService.Requested(tweaks))
		{
			byte[] array4 = MinimapBarIconService.Apply(result, tweaks, out string error4, out int placed);
			if (array4 != null && error4 == null)
			{
				result = array4;
				Console.WriteLine($"[MinimapTweaks] Значки HP/брони: {placed}.");
			}
			else
			{
				Console.WriteLine("[MinimapTweaks] Значки НЕ легли: " + (error4 ?? "неизвестная причина") + ".");
			}
		}
		int num;
		if (hitImage.HasValue)
		{
			(int, int, byte[]) valueOrDefault = hitImage.GetValueOrDefault();
			if (valueOrDefault.Item1 > 0 && valueOrDefault.Item2 > 0)
			{
				num = ((valueOrDefault.Item3 != null) ? 1 : 0);
				goto IL_05a3;
			}
		}
		num = 0;
		goto IL_05a3;
		IL_05a3:
		bool flag4 = (byte)num != 0;
		if ((object)tweaks != null && (tweaks.BarHpColor != null || tweaks.BarArmorColor != null || tweaks.BarHpGradient || tweaks.BarHpTroughColor != null || tweaks.BarArmorTroughColor != null))
		{
			bool flag5 = tweaks.BarHpColor != null || tweaks.BarHpGradient;
			bool flag6 = tweaks.BarArmorColor != null;
			bool flag7 = flag5 || tweaks.BarHpTroughColor != null;
			bool flag8 = flag6 || tweaks.BarArmorTroughColor != null;
			MinimapPartsCore.Call call4 = MinimapPartsCore.Run("fill_alpha", MinimapPartsCore.Input.Gfx, result, new Dictionary<string, object>
			{
				["hp_fill"] = flag5,
				["armour_fill"] = flag6,
				["hp_trough"] = flag7,
				["armour_trough"] = flag8
			});
			byte[] array5;
			int patched;
			string error5;
			if (call4.Done)
			{
				array5 = call4.Bytes;
				patched = call4.Int("patched");
				error5 = call4.Str("note");
			}
			else
			{
				array5 = MinimapBarFillAlphaService.RaiseFillAlpha(result, flag5, flag6, flag7, flag8, out error5, out patched);
				call4.Finish(array5, error5);
			}
			if (array5 != null)
			{
				result = array5;
				string? value3;
				if (patched > 0)
				{
					value3 = $"[MinimapTweaks] Альфа заливок бара поднята до 255 (стилей: {patched}).";
				}
				else
				{
					value3 = ((error5 == null) ? "[MinimapTweaks] Заливки бара уже непрозрачны - альфа не менялась." : ("[MinimapTweaks] Альфа заливок бара не менялась: " + error5 + "."));
				}
				Console.WriteLine(value3);
			}
			else
			{
				Console.WriteLine("[MinimapTweaks] Альфа заливок бара не поднята: " + error5 + " - цвет полос может выйти тусклее выбранного.");
			}
		}
		MinimapPartsCore.Call call5 = null;
		if (flag4 && (object)hitFrames == null && !hitFieldsOnly)
		{
			call5 = MinimapPartsCore.Run("hit", MinimapPartsCore.Input.Gfx, result, new Dictionary<string, object>
			{
				["rgba"] = new MinimapPartsCore.Rgba(hitImage.Value.Width, hitImage.Value.Height, hitImage.Value.Rgba),
				["scale_pct"] = tweaks?.HitScale ?? 100.0,
				["center_x"] = tweaks?.HitX,
				["center_y"] = tweaks?.HitY
			});
			if (call5.Done)
			{
				Console.WriteLine($"[MinimapTweaks] Картинка вспышки вшита ядром ({result.Length:N0} → {call5.Bytes.Length:N0} б, клипов: {call5.Int("sprites")}).");
				result = call5.Bytes;
				flag4 = false;
			}
		}
		if (flag4)
		{
			string path = Path.Combine(tempDir, "hit_probe.swf");
			byte[] array6 = (byte[])result.Clone();
			array6[0] = 70;
			array6[1] = 87;
			array6[2] = 83;
			File.WriteAllBytes(path, array6);
			string text4 = Path.Combine(tempDir, "hit_probe.xml");
			RunProcess(java.Get(JavaPin), $"-jar {Q(ffdecJar)} -swf2xml {Q(path)} {Q(text4)}");
			HashSet<int> hashSet = new HashSet<int>();
			int num2 = 0;
			if (File.Exists(text4))
			{
				XmlDocument xmlDocument = new XmlDocument();
				xmlDocument.Load(text4);
				foreach (XmlElement item2 in xmlDocument.SelectNodes("//item[(@type='PlaceObject2Tag' or @type='PlaceObject3Tag') and @name='healthHitMC']"))
				{
					if (int.TryParse(item2.GetAttribute("characterId"), out var result2) && result2 > 0)
					{
						hashSet.Add(result2);
					}
				}
				foreach (Match item3 in Regex.Matches(File.ReadAllText(text4), "(?:spriteId|shapeId|characterID|characterId|fontId)=\"(\\d+)\""))
				{
					num2 = Math.Max(num2, int.Parse(item3.Groups[1].Value));
				}
			}
			List<int> fieldIds = MinimapHitBitmapService.FieldHitIds(result).Where(hashSet.Contains).ToList();
			if (hitFieldsOnly)
			{
				hashSet.IntersectWith(fieldIds);
			}
			if (hashSet.Count == 0)
			{
				call5?.Finish(null, "healthHitMC не найден");
				if (!hitFieldsOnly)
				{
					hitNote = Loc.T("misc.hitFlashNotFound");
				}
				Console.WriteLine("[MinimapTweaks] healthHitMC не найден - картинка вспышки пропущена.");
			}
			else
			{
				byte[] array7 = MinimapHitBitmapService.ReplaceHitArt(result, hashSet, num2 + 1, num2 + 2, hitImage.Value.Width, hitImage.Value.Height, hitImage.Value.Rgba, out string error6, tweaks?.HitScale ?? 100.0, tweaks?.HitX, tweaks?.HitY, hitFrames);
				if (array7 != null)
				{
					List<int> list2 = (from id in hashSet
						where !fieldIds.Contains(id)
						orderby id
						select id).ToList();
					call5?.Finish(array7);
					Console.WriteLine($"[MinimapTweaks] {(hitFieldsOnly ? "Стоковая вспышка" : "Картинка вспышки")} вшита бинарным сплайсом ({result.Length:N0} → {array7.Length:N0} б, спрайты: {((list2.Count > 0) ? string.Join(",", list2) : "-")}{((fieldIds.Count > 0) ? ("; поля автора -> клип: " + string.Join(",", fieldIds)) : "")}).");
					result = array7;
				}
				else
				{
					call5?.Finish(null, error6);
					if (!hitFieldsOnly)
					{
						hitNote = Loc.T("misc.hitFlashNotEmbedded", ("reason", error6));
					}
					Console.WriteLine("[MinimapTweaks] Картинка вспышки НЕ вшита: " + error6 + " - твики применены без неё.");
				}
			}
		}
		if ((object)tweaks != null && tweaks.HitBigFill)
		{
			MinimapPartsCore.Call call6 = MinimapPartsCore.RunPrimary("hit", MinimapPartsCore.Input.Gfx, result, new Dictionary<string, object> { ["big_fill"] = true });
			if (call6.Done)
			{
				result = call6.Bytes;
				Console.WriteLine($"[MinimapTweaks] Вспышка на большой карте по всему окну (размещений: {call6.Int("big_fitted")}).");
			}
			else
			{
				Console.WriteLine("[MinimapTweaks] Вспышка на большой карте НЕ растянута: ядро не ответило - как в основе.");
			}
		}
		bool flag9 = MinimapScriptTweaksService.BarMoveRequested(tweaks) && !flag3;
		bool flag10 = MinimapScriptTweaksService.BigBarShadowRequested(tweaks) | flag2;
		if (flag9 | flag10)
		{
			MinimapPartsCore.Call call7 = MinimapPartsCore.Run("shadow", MinimapPartsCore.Input.Gfx, result, new Dictionary<string, object>
			{
				["small"] = flag9,
				["big"] = flag10,
				["drop_big_shadow"] = flag2,
				["drop_small_shadow"] = false
			});
			byte[] array8;
			string error7;
			int wrapped2;
			if (call7.Done)
			{
				array8 = call7.Bytes;
				error7 = null;
				wrapped2 = call7.Int("wrapped");
			}
			else
			{
				array8 = MinimapBarShadowService.WrapShadow(result, out error7, out wrapped2, flag9, flag10, flag2);
				call7.Finish(array8, error7);
			}
			if (array8 != null)
			{
				result = array8;
				Console.WriteLine((wrapped2 > 0) ? $"[MinimapTweaks] Подложка бара обёрнута в mgShadowMC (контейнеров: {wrapped2})." : "[MinimapTweaks] Кандидат подложки бара не найден - перенос без неё.");
			}
			else
			{
				Console.WriteLine("[MinimapTweaks] Обёртка подложки бара не удалась: " + error7 + " - перенос без неё.");
			}
		}
		if (tweaks.HideNorth)
		{
			MinimapPartsCore.Call call8 = MinimapPartsCore.Run("north", MinimapPartsCore.Input.Gfx, result, new Dictionary<string, object>());
			byte[] array9;
			bool found;
			string error8;
			if (call8.Done)
			{
				array9 = call8.Bytes;
				found = call8.Bool("found");
				error8 = call8.Str("note");
			}
			else
			{
				array9 = MinimapNorthBlipService.HideNorth(result, out error8, out found);
				call8.Finish(array9, error8);
			}
			if (array9 != null)
			{
				result = array9;
				Console.WriteLine(found ? "[MinimapTweaks] Буква N убрана (radar_north опустошён)." : ("[MinimapTweaks] Буква N: " + error8 + " - пропущено."));
			}
			else
			{
				Console.WriteLine("[MinimapTweaks] Буква N не убрана: " + error8 + ".");
			}
		}
		((int, int, byte[])?, string[], string, string)[] array10 = new ((int, int, byte[])?, string[], string, string)[2]
		{
			(arrowImage, MinimapBlipArtService.PlayerArrowExports, Loc.T("misc.blipPlayerArrow"), "стрелка игрока"),
			(gpsImage, MinimapBlipArtService.GpsBlipExports, Loc.T("misc.blipGps"), "метка GPS")
		};
		for (int num3 = 0; num3 < array10.Length; num3++)
		{
			((int, int, byte[])?, string[], string, string) tuple = array10[num3];
			var (tuple3, _, _, _) = tuple;
			if (!tuple3.HasValue)
			{
				continue;
			}
			(int, int, byte[]) valueOrDefault2 = tuple3.GetValueOrDefault();
			if (valueOrDefault2.Item1 > 0 && valueOrDefault2.Item2 > 0 && valueOrDefault2.Item3 != null)
			{
				MinimapPartsCore.Call call9 = MinimapPartsCore.Run("blip_art", MinimapPartsCore.Input.Gfx, result, new Dictionary<string, object>
				{
					["target"] = tuple.Item2,
					["rgba"] = new MinimapPartsCore.Rgba(valueOrDefault2.Item1, valueOrDefault2.Item2, valueOrDefault2.Item3)
				});
				byte[] array11;
				string error9;
				int replaced;
				if (call9.Done && call9.Int("replaced") > 0)
				{
					array11 = call9.Bytes;
					error9 = null;
					replaced = call9.Int("replaced");
				}
				else
				{
					array11 = MinimapBlipArtService.ReplaceBlipArt(result, tuple.Item2, valueOrDefault2.Item1, valueOrDefault2.Item2, valueOrDefault2.Item3, out error9, out replaced);
					call9.Finish(array11, error9);
				}
				if (array11 != null && replaced > 0)
				{
					result = array11;
					Console.WriteLine($"[MinimapTweaks] {tuple.Item4}: картинка вшита (спрайтов: {replaced}).");
				}
				else
				{
					string text5 = Loc.T("misc.blipNotReplaced", ("what", tuple.Item3), ("reason", error9 ?? Loc.T("misc.reasonUnknown")));
					hitNote = ((hitNote == null) ? text5 : (hitNote + "; " + text5));
					Console.WriteLine($"[MinimapTweaks] {tuple.Item4} НЕ заменена: {error9 ?? "неизвестная причина"}.");
				}
			}
		}
		if ((object)tweaks != null && MinimapMarkerService.Requested(tweaks.Markers))
		{
			List<string> list3 = new List<string>();
			byte[] array12 = MinimapMarkerService.Apply(result, tweaks.Markers, list3);
			foreach (string item4 in list3)
			{
				Console.WriteLine("[MinimapTweaks] Стрелка и группа: " + item4);
			}
			if (list3.Count > 0)
			{
				string text6 = Loc.T("misc.minimapMarkersPartial");
				hitNote = ((hitNote == null) ? text6 : (hitNote + "; " + text6));
			}
			if (array12 != result)
			{
				Console.WriteLine($"[MinimapTweaks] Стрелка и группа: {result.Length:N0} -> {array12.Length:N0} б.");
			}
			result = array12;
		}
		if ((object)tweaks != null && MinimapBlipIconService.Requested(tweaks.Blips))
		{
			List<string> list4 = new List<string>();
			byte[] array13 = MinimapBlipIconService.Apply(result, tweaks.Blips, list4);
			foreach (string item5 in list4)
			{
				Console.WriteLine("[MinimapTweaks] Иконки карты: " + item5);
			}
			if (list4.Count > 0)
			{
				string text7 = Loc.T("misc.minimapBlipsPartial");
				hitNote = ((hitNote == null) ? text7 : (hitNote + "; " + text7));
			}
			if (array13 != result)
			{
				Console.WriteLine($"[MinimapTweaks] Иконки карты: {result.Length:N0} -> {array13.Length:N0} б.");
			}
			result = array13;
		}
		if ((object)tweaks != null && MinimapBorderService.Requested(tweaks))
		{
			string text8 = MinimapPartsCore.Settings(tweaks);
			MinimapPartsCore.Call call10 = MinimapPartsCore.Run("border", MinimapPartsCore.Input.Gfx, (text8 == null) ? null : result, new Dictionary<string, object> { ["settings"] = text8 });
			byte[] array14;
			string error10;
			int placed2;
			if (call10.Done)
			{
				array14 = call10.Bytes;
				error10 = null;
				placed2 = call10.Int("placed");
			}
			else
			{
				array14 = MinimapBorderService.Apply(result, tweaks, out error10, out placed2);
				call10.Finish((error10 == null) ? array14 : null, error10);
			}
			if (array14 != null && error10 == null)
			{
				result = array14;
				Console.WriteLine($"[MinimapTweaks] Рамка радара вшита (карт: {placed2}).");
			}
			else
			{
				string text9 = Loc.T("misc.blipNotReplaced", ("what", Loc.T("misc.minimapBorder")), ("reason", error10 ?? Loc.T("misc.reasonUnknown")));
				hitNote = ((hitNote == null) ? text9 : (hitNote + "; " + text9));
				Console.WriteLine("[MinimapTweaks] Рамка радара НЕ вшита: " + (error10 ?? "неизвестная причина") + ".");
			}
		}
		if ((object)logo != null)
		{
			IReadOnlyList<(int, int, byte[])> frames = logo.Frames;
			if (frames != null && frames.Count > 0)
			{
				byte[] array15 = CoreLogo(result, logo, big: false, out string error11);
				if (array15 != null && error11 == null)
				{
					result = array15;
					Console.WriteLine($"[MinimapTweaks] Логотип вшит (кадров: {logo.Frames.Count}).");
				}
				else
				{
					string text10 = Loc.T("misc.blipNotReplaced", ("what", Loc.T("misc.minimapLogo")), ("reason", error11 ?? Loc.T("misc.reasonUnknown")));
					hitNote = ((hitNote == null) ? text10 : (hitNote + "; " + text10));
					Console.WriteLine("[MinimapTweaks] Логотип НЕ вшит: " + (error11 ?? "неизвестная причина") + ".");
				}
			}
		}
		if ((object)logoBig != null)
		{
			IReadOnlyList<(int, int, byte[])> frames = logoBig.Frames;
			if (frames != null && frames.Count > 0)
			{
				byte[] array16 = CoreLogo(result, logoBig, big: true, out string error12);
				if (array16 != null && error12 == null)
				{
					result = array16;
					Console.WriteLine($"[MinimapTweaks] Логотип увеличенной вшит (кадров: {logoBig.Frames.Count}).");
				}
				else
				{
					string text11 = Loc.T("misc.blipNotReplaced", ("what", Loc.T("misc.minimapLogo")), ("reason", error12 ?? Loc.T("misc.reasonUnknown")));
					hitNote = ((hitNote == null) ? text11 : (hitNote + "; " + text11));
					Console.WriteLine("[MinimapTweaks] Логотип увеличенной НЕ вшит: " + (error12 ?? "неизвестная причина") + ".");
				}
			}
		}
		return result;
	}

	private static MinimapPartsCore.Call CoreKit(byte[] gfx, MinimapBarKit? kit, bool noBg, bool bigSeparate, MinimapBarKit? bigKit, bool bigNoBg)
	{
		string dir = null;
		bool ok = true;
		Dictionary<string, object> dictionary = new Dictionary<string, object>
		{
			["bar_kit"] = Arg(kit),
			["bar_big_kit"] = (bigSeparate ? Arg(bigKit) : null),
			["bar_no_bg"] = noBg,
			["bar_big_separate"] = bigSeparate,
			["bar_big_no_bg"] = bigNoBg
		};
		dictionary["kits_dir"] = dir;
		return MinimapPartsCore.Run("bar_kit", MinimapPartsCore.Input.Gfx, ok ? gfx : null, dictionary);
		Dictionary<string, object?>? Arg(MinimapBarKit? k)
		{
			if ((object)k == null)
			{
				return null;
			}
			string text = KitsDirOf(k.Id);
			if (text == null || (dir != null && dir != text))
			{
				ok = false;
				return null;
			}
			dir = text;
			string[] array = MinimapBarKitService.TintOf(k);
			return new Dictionary<string, object>
			{
				["id"] = k.Id,
				["hp"] = ((array != null) ? array[0] : null),
				["ar"] = ((array != null) ? array[1] : null),
				["hp_trough"] = ((array != null) ? array[2] : null),
				["ar_trough"] = ((array != null) ? array[3] : null),
				["bg"] = ((array != null) ? array[4] : null)
			};
		}
	}

	internal static byte[] ApplyFonts(byte[] gfx, string? digitsFont, string? customText, List<string> notes)
	{
		MinimapPartsCore.Call call = null;
		if (!MinimapOwnFont.IsOwn(digitsFont))
		{
			string text = MinimapPartsCore.FontsDir();
			call = MinimapPartsCore.Run("fonts", MinimapPartsCore.Input.Gfx, (text == null) ? null : gfx, new Dictionary<string, object>
			{
				["digits_font"] = digitsFont,
				["custom_text"] = customText,
				["fonts_dir"] = text
			});
			if (call.Done)
			{
				notes.AddRange(call.Notes());
				return call.Bytes;
			}
		}
		byte[] gfx2 = MinimapFontRetarget.Apply(gfx, digitsFont, notes);
		gfx2 = MinimapTextFont.Apply(gfx2, customText, notes);
		call?.Finish(gfx2);
		return gfx2;
	}

	private static byte[]? CoreLogo(byte[] gfx, MinimapLogoSpec logo, bool big, out string? error)
	{
		MinimapPartsCore.Call call = null;
		if (logo.Frames.Count == 1)
		{
			(int, int, byte[]) tuple = logo.Frames[0];
			call = MinimapPartsCore.Run("logo", MinimapPartsCore.Input.Gfx, gfx, new Dictionary<string, object>
			{
				["rgba"] = new MinimapPartsCore.Rgba(tuple.Item1, tuple.Item2, tuple.Item3),
				["w"] = logo.W,
				["x"] = logo.X,
				["y"] = logo.Y,
				["alpha_pct"] = logo.AlphaPct,
				["rot_deg"] = logo.RotDeg,
				["big"] = big
			});
			if (call.Done)
			{
				error = null;
				return call.Bytes;
			}
		}
		byte[] array = MinimapLogoService.AddLogo(gfx, logo, big, out error);
		call?.Finish((error == null) ? array : null, error);
		return array;
	}

	private static string ResolveAdditionalsFile(params string[] segments)
	{
		string text = Path.Combine(new string[2]
		{
			AppDomain.CurrentDomain.BaseDirectory,
			"additionals"
		}.Concat(segments).ToArray());
		if (File.Exists(text))
		{
			return text;
		}
		if (ElevatedFolders.AllowDevLookups)
		{
			string text2 = AppDomain.CurrentDomain.BaseDirectory;
			for (int i = 0; i < 8; i++)
			{
				if (string.IsNullOrEmpty(text2))
				{
					break;
				}
				if (SafePath.IsFilesystemRoot(text2))
				{
					break;
				}
				string text3 = Path.Combine(new string[2] { text2, "additionals" }.Concat(segments).ToArray());
				if (File.Exists(text3))
				{
					return text3;
				}
				text2 = Path.GetDirectoryName(text2);
			}
		}
		string text4 = Path.Combine(ElevatedFolders.LocalDataRoot, "additionals");
		string text5 = Path.Combine(new string[1] { text4 }.Concat(segments).ToArray());
		if (File.Exists(text5))
		{
			ElevatedFolders.ProtectResult protectResult = ElevatedFolders.CheckForExec(text4);
			if (protectResult.SafeToExecute)
			{
				return text5;
			}
			Console.WriteLine($"[MinimapBuilder] {text5} не беру: {text4} не заперта лаунчером ({protectResult.Error})");
		}
		return text;
	}

	private static string ResolveBundledJava()
	{
		return ResolveAdditionalsFile("jre", "bin", "java.exe");
	}

	private static string PinTool(string? given, string bundled, string bareName)
	{
		if (ElevatedFolders.AllowDevLookups)
		{
			if (string.IsNullOrWhiteSpace(given))
			{
				if (!File.Exists(bundled))
				{
					return bareName;
				}
				return bundled;
			}
			return given;
		}
		if (!string.IsNullOrWhiteSpace(given))
		{
			if (ElevatedFolders.IsTrustedToolPath(given, out string reason))
			{
				return given;
			}
			Console.WriteLine($"[MinimapBuilder] {bareName}: «{given}» не запускаю ({reason}) - беру {bundled}");
		}
		if (!File.Exists(bundled))
		{
			Console.WriteLine($"[MinimapBuilder] {bareName}: своего нет ({bundled}) - запуск не состоится, из PATH не беру");
		}
		return bundled;
	}

	private bool PatchMinimapFile(string minimapPath, byte healthR, byte healthG, byte healthB, byte armourR, byte armourG, byte armourB, string? customHitmarkerPath, string ffdecJar, MinimapJavaSource java, string swfmillExe, MinimapTweaks? tweaks = null, bool applyColors = true, (int Width, int Height, byte[] Rgba)? hitImage = null, (int Width, int Height, byte[] Rgba)? arrowImage = null, (int Width, int Height, byte[] Rgba)? gpsImage = null, MinimapLogoSpec? logo = null, MinimapBarKit? barKit = null, bool barNoBg = false, MinimapBarKit? barBigKit = null, MinimapLogoSpec? logoBig = null, MinimapHitFrames? hitFrames = null)
	{
		string text = Path.Combine(Path.GetTempPath(), "MinimapPatch_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Path.Combine(text, "minimap.gfx");
			File.Copy(minimapPath, text2, overwrite: true);
			bool hitFieldsOnly = false;
			if ((object)tweaks != null)
			{
				if (hitImage.HasValue)
				{
					(int, int, byte[]) valueOrDefault = hitImage.GetValueOrDefault();
					if (valueOrDefault.Item1 > 0 && valueOrDefault.Item2 > 0)
					{
						goto IL_00da;
					}
				}
				int? hitAlpha = tweaks.HitAlpha;
				if ((!hitAlpha.HasValue || hitAlpha.GetValueOrDefault() != 0) && MinimapScriptTweaksService.AnyRequested(tweaks) && MinimapHitBitmapService.FieldHitIds(File.ReadAllBytes(text2)).Count > 0)
				{
					hitImage = MinimapHitBitmapService.StockFlashImage();
					hitFrames = null;
					hitFieldsOnly = true;
					tweaks = tweaks with
					{
						HitNoRedTint = true,
						HitArtBaked = true
					};
					Console.WriteLine("[MinimapBuilder] У основы вместо клипа вспышки поле автора - ставлю стоковую вспышку.");
				}
			}
			goto IL_00da;
			IL_07d5:
			int num;
			if (((uint)num | (barNoBg ? 1u : 0u)) != 0 || (object)barBigKit != null || ((object)tweaks != null && tweaks.BarBigOwn && tweaks.BarBigNoBg) || MinimapBarFxService.Requested(tweaks) || MinimapBarIconService.Requested(tweaks) || MinimapBorderService.Requested(tweaks) || MinimapMarkerService.Requested(tweaks?.Markers) || MinimapBlipIconService.Requested(tweaks?.Blips))
			{
				try
				{
					byte[] bytes = ApplyBinarySplices(File.ReadAllBytes(text2), tweaks, hitImage, arrowImage, gpsImage, text, java, ffdecJar, out string hitNote, logo, barKit, barNoBg, barBigKit, logoBig, hitFrames, hitFieldsOnly);
					File.WriteAllBytes(text2, bytes);
					if (hitNote != null)
					{
						Console.WriteLine("[MinimapBuilder] Бинарные твики: " + hitNote);
					}
				}
				catch (MinimapJavaUnavailableException)
				{
					throw;
				}
				catch (Exception ex2)
				{
					Console.WriteLine("[MinimapBuilder] Бинарные твики не применились: " + ex2.Message);
				}
			}
			goto IL_08a4;
			IL_08a4:
			if (tweaks?.DigitsFont != null)
			{
				try
				{
					List<string> list = new List<string>();
					File.WriteAllBytes(text2, MinimapFontRetarget.Apply(File.ReadAllBytes(text2), tweaks.DigitsFont, list));
					foreach (string item in list)
					{
						Console.WriteLine(item);
					}
				}
				catch (Exception ex3)
				{
					Console.WriteLine("[MinimapBuilder] Шрифт не применился: " + ex3.Message);
				}
			}
			if (!string.IsNullOrWhiteSpace(tweaks?.CustomText))
			{
				try
				{
					List<string> list2 = new List<string>();
					File.WriteAllBytes(text2, MinimapTextFont.Apply(File.ReadAllBytes(text2), tweaks.CustomText, list2));
					foreach (string item2 in list2)
					{
						Console.WriteLine(item2);
					}
				}
				catch (Exception ex4)
				{
					Console.WriteLine("[MinimapBuilder] Шрифт текста не применился: " + ex4.Message);
				}
			}
			File.Copy(text2, minimapPath, overwrite: true);
			bool flag;
			return flag;
			IL_07d4:
			num = 1;
			goto IL_07d5;
			IL_00da:
			flag = false;
			bool flag2 = (object)tweaks != null && MinimapScriptTweaksService.AnyRequested(tweaks);
			bool flag3 = false;
			if (!applyColors & flag2)
			{
				var (array, flag4) = ScriptViaCore(File.ReadAllBytes(text2), tweaks);
				if (array != null)
				{
					flag3 = true;
					if (flag4)
					{
						File.WriteAllBytes(text2, array);
						flag = true;
						Console.WriteLine("[MinimapBuilder] Скрипт - ядром (minimap.tweaks), без ffdec.");
					}
				}
			}
			string text3 = Path.Combine(text, "minimap_ffdec.swf");
			string path = Path.Combine(text, "scripts");
			Directory.CreateDirectory(path);
			if (applyColors || (flag2 && !flag3))
			{
				File.Copy(text2, text3, overwrite: true);
				SwapGfxHeader(text3, toSwf: true);
				RunProcess(java.Get(JavaPin), $"-jar {Q(ffdecJar)} -export script {Q(path)} {Q(text3)}");
			}
			bool flag5 = false;
			string[] files = Directory.GetFiles(path, "*.as", SearchOption.AllDirectories);
			foreach (string path2 in files)
			{
				string text4 = File.ReadAllText(path2);
				bool flag6 = false;
				string pattern = "([a-zA-Z0-9_\\.]*colourHealth)\\s*=\\s*\\{[^\\}]+\\};";
				string pattern2 = "([a-zA-Z0-9_\\.]*colourArmour)\\s*=\\s*\\{[^\\}]+\\};";
				if (applyColors)
				{
					if (Regex.IsMatch(text4, pattern) || Regex.IsMatch(text4, pattern2))
					{
						text4 = Regex.Replace(text4, pattern, $"$1 = {{r:{healthR},g:{healthG},b:{healthB}}};");
						text4 = Regex.Replace(text4, pattern2, $"$1 = {{r:{armourR},g:{armourG},b:{armourB}}};");
						flag6 = true;
					}
					else if (text4.Contains("function SETUP_HEALTH_ARMOUR", StringComparison.Ordinal))
					{
						string pattern3 = "(function\\s+SETUP_HEALTH_ARMOUR\\s*\\([^\\)]*\\)\\s*\\{)";
						string replacement = "$1\n" + $"         this.colourHealth = {{r:{healthR}, g:{healthG}, b:{healthB}}};\n" + $"         this.colourArmour = {{r:{armourR}, g:{armourG}, b:{armourB}}};\n";
						text4 = Regex.Replace(text4, pattern3, replacement);
						text4 = Regex.Replace(text4, "([^\\r\\n]*setHudColour\\([^)]*HUD_COLOUR_GREEN\\s*,\\s*this\\.colourHealth\\s*\\)\\s*;)", "$1\n            " + $"this.colourHealth = {{r:{healthR}, g:{healthG}, b:{healthB}}};");
						text4 = Regex.Replace(text4, "([^\\r\\n]*setHudColour\\([^)]*HUD_COLOUR_BLUE\\s*,\\s*this\\.colourArmour\\s*\\)\\s*;)", "$1\n            " + $"this.colourArmour = {{r:{armourR}, g:{armourG}, b:{armourB}}};");
						flag6 = true;
					}
				}
				if ((object)tweaks != null && MinimapScriptTweaksService.AnyRequested(tweaks) && text4.Contains("function SETUP_HEALTH_ARMOUR", StringComparison.Ordinal))
				{
					List<string> list3 = new List<string>();
					text4 = MinimapScriptTweaksService.Apply(text4, tweaks, list3, out var changed);
					foreach (string item3 in list3)
					{
						Console.WriteLine("[MinimapBuilder] " + item3);
					}
					if (changed)
					{
						flag6 = true;
					}
				}
				if (flag6)
				{
					File.WriteAllText(path2, text4);
					flag5 = true;
				}
			}
			if (flag5)
			{
				string text5 = Path.Combine(text, "minimap_patched.swf");
				RunProcess(java.Get(JavaPin), $"-jar {Q(ffdecJar)} -importScript {Q(text3)} {Q(text5)} {Q(path)}");
				if (File.Exists(text5))
				{
					SwapGfxHeader(text5, toSwf: false);
					File.Copy(text5, text2, overwrite: true);
					flag = true;
				}
				else
				{
					Console.WriteLine("[MinimapBuilder] Предупреждение: ffdec importScript не выдал файл - цвета не записаны.");
				}
			}
			else if (applyColors)
			{
				flag = PatchSpritesFallback(text2, text, swfmillExe, healthR, healthG, healthB, armourR, armourG, armourB);
				if (!flag)
				{
					Console.WriteLine("[MinimapBuilder] Предупреждение: не удалось изменить цвета minimap.gfx.");
				}
			}
			if (!string.IsNullOrWhiteSpace(customHitmarkerPath) && File.Exists(customHitmarkerPath))
			{
				ReplaceHitImage(text2, customHitmarkerPath, text, swfmillExe, ffdecJar, java);
			}
			if ((object)tweaks != null)
			{
				if (hitImage.HasValue)
				{
					(int, int, byte[]) valueOrDefault = hitImage.GetValueOrDefault();
					if (valueOrDefault.Item1 > 0 && valueOrDefault.Item2 > 0)
					{
						goto IL_07d4;
					}
				}
				if (tweaks.HideNorth || MinimapScriptTweaksService.BarMoveRequested(tweaks) || tweaks.BarHpColor != null || tweaks.BarArmorColor != null || tweaks.BarHpGradient || tweaks.BarHpTroughColor != null || tweaks.BarArmorTroughColor != null)
				{
					goto IL_07d4;
				}
				if (arrowImage.HasValue)
				{
					(int, int, byte[]) valueOrDefault = arrowImage.GetValueOrDefault();
					if (valueOrDefault.Item1 > 0 && valueOrDefault.Item2 > 0)
					{
						goto IL_07d4;
					}
				}
				if (gpsImage.HasValue)
				{
					(int, int, byte[]) valueOrDefault = gpsImage.GetValueOrDefault();
					if (valueOrDefault.Item1 > 0 && valueOrDefault.Item2 > 0)
					{
						goto IL_07d4;
					}
				}
				if ((object)logo != null)
				{
					IReadOnlyList<(int, int, byte[])> frames = logo.Frames;
					if (frames != null && frames.Count > 0)
					{
						goto IL_07d4;
					}
				}
				if ((object)logoBig != null)
				{
					IReadOnlyList<(int, int, byte[])> frames = logoBig.Frames;
					if (frames != null && frames.Count > 0)
					{
						goto IL_07d4;
					}
				}
				num = (((object)barKit != null) ? 1 : 0);
				goto IL_07d5;
			}
			goto IL_08a4;
		}
		finally
		{
			TryDeleteDirectory(text);
		}
	}

	private bool PatchSpritesFallback(string gfxPath, string tempDirectory, string swfmillPath, byte healthR, byte healthG, byte healthB, byte armourR, byte armourG, byte armourB)
	{
		string text = Path.Combine(tempDirectory, "minimap_export.xml");
		SwapGfxHeader(gfxPath, toSwf: true);
		try
		{
			RunProcess(swfmillPath, "swf2xml " + Q(gfxPath) + " " + Q(text));
			if (!File.Exists(text))
			{
				return false;
			}
			XDocument xDocument = XDocument.Load(text);
			bool flag = false;
			foreach (XElement item in from e in xDocument.Descendants()
				where e.Name.LocalName == "PlaceObject2" || e.Name.LocalName == "PlaceObject3"
				select e)
			{
				XAttribute xAttribute = item.Attribute("name");
				if (xAttribute != null)
				{
					string text2 = xAttribute.Value.ToLowerInvariant();
					if (text2.Contains("health", StringComparison.Ordinal))
					{
						ApplyColorTransform(item, healthR, healthG, healthB);
						flag = true;
					}
					else if (text2.Contains("armou", StringComparison.Ordinal) || text2.Contains("armor", StringComparison.Ordinal))
					{
						ApplyColorTransform(item, armourR, armourG, armourB);
						flag = true;
					}
				}
			}
			var source = new[]
			{
				new
				{
					R = "114",
					G = "204",
					B = "114"
				},
				new
				{
					R = "171",
					G = "237",
					B = "171"
				}
			};
			var source2 = new[]
			{
				new
				{
					R = "93",
					G = "182",
					B = "229"
				},
				new
				{
					R = "101",
					G = "180",
					B = "212"
				}
			};
			foreach (XElement item2 in xDocument.Descendants("Color"))
			{
				XAttribute red = item2.Attribute("red");
				XAttribute green = item2.Attribute("green");
				XAttribute blue = item2.Attribute("blue");
				if (red != null && green != null && blue != null)
				{
					if (source.Any(c => c.R == red.Value && c.G == green.Value && c.B == blue.Value))
					{
						red.Value = healthR.ToString();
						green.Value = healthG.ToString();
						blue.Value = healthB.ToString();
						flag = true;
					}
					else if (source2.Any(c => c.R == red.Value && c.G == green.Value && c.B == blue.Value))
					{
						red.Value = armourR.ToString();
						green.Value = armourG.ToString();
						blue.Value = armourB.ToString();
						flag = true;
					}
				}
			}
			if (!flag)
			{
				return false;
			}
			xDocument.Save(text);
			string text3 = Path.Combine(tempDirectory, "minimap_patched_fallback.gfx");
			RunProcess(swfmillPath, "xml2swf " + Q(text) + " " + Q(text3));
			if (!File.Exists(text3))
			{
				return false;
			}
			SwapGfxHeader(text3, toSwf: false);
			File.Copy(text3, gfxPath, overwrite: true);
			return true;
		}
		finally
		{
			SwapGfxHeader(gfxPath, toSwf: false);
		}
	}

	private void ReplaceHitImage(string gfxPath, string customImagePath, string tempDirectory, string swfmillPath, string ffdecPath, MinimapJavaSource java)
	{
		string text = Path.Combine(tempDirectory, "minimap_struct.xml");
		string text2 = Path.Combine(tempDirectory, "temp_in.swf");
		string path = Path.Combine(tempDirectory, "clean_in.swf");
		File.Copy(gfxPath, text2, overwrite: true);
		SwapGfxHeader(text2, toSwf: true);
		RunProcess(swfmillPath, "swf2xml " + Q(text2) + " " + Q(text));
		if (!File.Exists(text))
		{
			return;
		}
		XDocument xDocument = XDocument.Load(text);
		XElement xElement = xDocument.Descendants().FirstOrDefault((XElement e) => (e.Name.LocalName == "PlaceObject2" || e.Name.LocalName == "PlaceObject3") && e.Attribute("name")?.Value == "healthHitMC");
		if (xElement == null)
		{
			return;
		}
		string spriteId = xElement.Attribute("objectID")?.Value;
		XElement xElement2 = xDocument.Descendants("DefineSprite").FirstOrDefault((XElement e) => e.Attribute("objectID")?.Value == spriteId);
		if (xElement2 == null)
		{
			return;
		}
		XElement xElement3 = xElement2.Descendants().FirstOrDefault((XElement e) => e.Name.LocalName == "PlaceObject2" || e.Name.LocalName == "PlaceObject3");
		if (xElement3 == null)
		{
			return;
		}
		string shapeId = xElement3.Attribute("objectID")?.Value;
		if (string.IsNullOrWhiteSpace(shapeId))
		{
			return;
		}
		xElement3.Element("colorTransform")?.Remove();
		xElement.Element("colorTransform")?.Remove();
		string text3 = shapeId;
		XElement xElement4 = xDocument.Descendants().FirstOrDefault((XElement e) => e.Name.LocalName.StartsWith("DefineShape", StringComparison.Ordinal) && e.Attribute("objectID")?.Value == shapeId);
		if (xElement4 != null)
		{
			XElement xElement5 = xElement4.Descendants().FirstOrDefault((XElement e) => e.Name.LocalName == "FillStyle" && e.Attribute("objectID") != null);
			if (xElement5 != null)
			{
				text3 = xElement5.Attribute("objectID").Value;
			}
			else
			{
				XElement xElement6 = xElement4.Descendants().FirstOrDefault((XElement e) => e.Attribute("objectID") != null || e.Attribute("bitmapID") != null);
				if (xElement6 != null)
				{
					text3 = xElement6.Attribute("objectID")?.Value ?? xElement6.Attribute("bitmapID")?.Value ?? text3;
				}
			}
		}
		if (!ushort.TryParse(text3, NumberStyles.None, CultureInfo.InvariantCulture, out var _))
		{
			throw new InvalidDataException(Loc.T("error.minimap.hitImageIdInvalid", ("id", text3)));
		}
		xDocument.Save(text);
		RunProcess(swfmillPath, "xml2swf " + Q(text) + " " + Q(path));
		if (File.Exists(path))
		{
			string extension = Path.GetExtension(customImagePath);
			string text4 = Path.Combine(tempDirectory, "custom_hit_" + text3 + extension);
			File.Copy(customImagePath, text4, overwrite: true);
			string text5 = Path.Combine(tempDirectory, "minimap_patched_image.swf");
			RunProcess(java.Get(JavaPin), $"-jar {Q(ffdecPath)} -replace {Q(path)} {Q(text5)} {text3} {Q(text4)}");
			if (File.Exists(text5))
			{
				SwapGfxHeader(text5, toSwf: false);
				File.Copy(text5, gfxPath, overwrite: true);
			}
		}
	}

	private static void ApplyColorTransform(XElement placeObject, byte red, byte green, byte blue)
	{
		XElement xElement = placeObject.Element("colorTransform");
		if (xElement == null)
		{
			xElement = new XElement("colorTransform");
			placeObject.AddFirst(xElement);
		}
		XElement xElement2 = xElement.Element("ColorTransform");
		if (xElement2 == null)
		{
			xElement2 = new XElement("ColorTransform");
			xElement.Add(xElement2);
		}
		xElement2.SetAttributeValue("redMultTerm", "0");
		xElement2.SetAttributeValue("greenMultTerm", "0");
		xElement2.SetAttributeValue("blueMultTerm", "0");
		xElement2.SetAttributeValue("redAdd", red.ToString());
		xElement2.SetAttributeValue("greenAdd", green.ToString());
		xElement2.SetAttributeValue("blueAdd", blue.ToString());
	}

	private static void SwapGfxHeader(string filePath, bool toSwf)
	{
		if (!File.Exists(filePath))
		{
			return;
		}
		byte[] array = new byte[3];
		using FileStream fileStream = new FileStream(filePath, FileMode.Open, FileAccess.ReadWrite);
		if (fileStream.Length < 3)
		{
			return;
		}
		fileStream.Read(array, 0, 3);
		if (toSwf)
		{
			if (array[0] == 67 && array[1] == 70 && array[2] == 88)
			{
				fileStream.Position = 1L;
				fileStream.WriteByte(87);
				fileStream.WriteByte(83);
			}
			else if (array[0] == 71 && array[1] == 70 && array[2] == 88)
			{
				fileStream.Position = 0L;
				fileStream.WriteByte(70);
				fileStream.WriteByte(87);
				fileStream.WriteByte(83);
			}
		}
		else if (array[0] == 67 && array[1] == 87 && array[2] == 83)
		{
			fileStream.Position = 1L;
			fileStream.WriteByte(70);
			fileStream.WriteByte(88);
		}
		else if (array[0] == 70 && array[1] == 87 && array[2] == 83)
		{
			fileStream.Position = 0L;
			fileStream.WriteByte(71);
			fileStream.WriteByte(70);
			fileStream.WriteByte(88);
		}
	}

	private static string Q(string path)
	{
		return "\"" + AnsiPath.ForArg(path) + "\"";
	}

	private static ToolRun RunProcessChecked(string fileName, string arguments)
	{
		StringBuilder stderr = new StringBuilder();
		try
		{
			using Process process = new Process
			{
				StartInfo = new ProcessStartInfo
				{
					FileName = AnsiPath.ForExe(fileName),
					Arguments = arguments,
					UseShellExecute = false,
					CreateNoWindow = true,
					RedirectStandardOutput = true,
					RedirectStandardError = true
				}
			};
			JavaLaunch.Apply(process.StartInfo);
			process.OutputDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				if (!string.IsNullOrWhiteSpace(e.Data))
				{
					Console.WriteLine("   [Tool] " + e.Data);
				}
			};
			process.ErrorDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				if (!string.IsNullOrWhiteSpace(e.Data))
				{
					Console.WriteLine("   [Tool Error] " + e.Data);
					if (stderr.Length < 400)
					{
						stderr.AppendLine(e.Data.Trim());
					}
				}
			};
			process.Start();
			JavaLaunch.Started(process.StartInfo, process, "/_/MiamiGraphics.Core/Services/MinimapBuilderService.cs", "RunProcessChecked");
			try
			{
				process.PriorityClass = ProcessPriorityClass.BelowNormal;
			}
			catch
			{
			}
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			if (!process.WaitForExit(120000))
			{
				Console.WriteLine("[MinimapBuilder] tool timed out after 120s - killing.");
				try
				{
					process.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				return new ToolRun(-1, Loc.T("error.toolTimedOut", ("tool", Path.GetFileName(fileName)), ("sec", 120)));
			}
			int exitCode = process.ExitCode;
			if (exitCode == 0)
			{
				return new ToolRun(0, string.Empty);
			}
			string text = stderr.ToString().Trim();
			return new ToolRun(exitCode, Loc.T("error.toolExitCode", ("tool", Path.GetFileName(fileName)), ("code", exitCode)) + ((text.Length > 0) ? (" (" + text + ")") : string.Empty));
		}
		catch (Exception ex)
		{
			return new ToolRun(-1, Loc.T("error.toolStartFailed", ("tool", Path.GetFileName(fileName)), ("reason", ex.GetType().Name + ": " + ex.Message)));
		}
	}

	private static void RunProcess(string fileName, string arguments)
	{
		using Process process = new Process
		{
			StartInfo = new ProcessStartInfo
			{
				FileName = AnsiPath.ForExe(fileName),
				Arguments = arguments,
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			}
		};
		JavaLaunch.Apply(process.StartInfo);
		process.OutputDataReceived += (object _, DataReceivedEventArgs e) =>
		{
			if (!string.IsNullOrWhiteSpace(e.Data))
			{
				Console.WriteLine("   [Tool] " + e.Data);
			}
		};
		process.ErrorDataReceived += (object _, DataReceivedEventArgs e) =>
		{
			if (!string.IsNullOrWhiteSpace(e.Data))
			{
				Console.WriteLine("   [Tool Error] " + e.Data);
			}
		};
		process.Start();
		JavaLaunch.Started(process.StartInfo, process, "/_/MiamiGraphics.Core/Services/MinimapBuilderService.cs", "RunProcess");
		try
		{
			process.PriorityClass = ProcessPriorityClass.BelowNormal;
		}
		catch
		{
		}
		process.BeginOutputReadLine();
		process.BeginErrorReadLine();
		if (!process.WaitForExit(120000))
		{
			Console.WriteLine("[MinimapBuilder] tool timed out after 120s - killing.");
			try
			{
				process.Kill(entireProcessTree: true);
				return;
			}
			catch
			{
				return;
			}
		}
	}

	private static void TryDeleteDirectory(string path)
	{
		if (!Directory.Exists(path))
		{
			return;
		}
		try
		{
			Directory.Delete(path, recursive: true);
		}
		catch
		{
		}
	}
}
