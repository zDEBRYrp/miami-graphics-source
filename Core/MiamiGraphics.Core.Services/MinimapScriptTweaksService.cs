using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services;

public static class MinimapScriptTweaksService
{
	private readonly record struct BarColors(string? Hp, string? Ar, string? HpTr, string? ArTr);

	public readonly record struct SplitBarPlace(double X, double Y, double Cos, double Sin, double Rot, double Len, double Th);

	private static readonly Regex HitFadeDefault = new Regex("(if\\s*\\(\\s*fadeTime\\s*==\\s*undefined\\s*\\)\\s*\\{\\s*)fadeTime\\s*=\\s*\\d*\\.?\\d+\\s*;", RegexOptions.Compiled);

	private const double BigShadowMargin = 0.4115226337448559;

	private static readonly string[] SplitLayouts = new string[9] { "topRow", "bottomRow", "topStack", "bottomStack", "leftColumns", "rightColumns", "leftLine", "rightLine", "free" };

	private const double SplitGap = 1.5;

	public static bool AlreadyTweaked(string asText)
	{
		if (!string.IsNullOrEmpty(asText))
		{
			if (!asText.Contains("__MGTWEAK__", StringComparison.Ordinal) && !asText.Contains("\"mgPopMC\"", StringComparison.Ordinal) && !asText.Contains("__mgPop_beg", StringComparison.Ordinal))
			{
				return asText.Contains("__mgBar_beg", StringComparison.Ordinal);
			}
			return true;
		}
		return false;
	}

	public static bool AnyRequested(MinimapTweaks? t)
	{
		bool flag = (object)t != null;
		if (flag)
		{
			bool flag2 = t.Digits || t.DamagePopup || t.HealPopup || t.ArmorPopup || !string.IsNullOrWhiteSpace(t.CustomText) || t.LowHpThreshold.HasValue || t.LowHpColor != null || t.HitAlpha.HasValue || t.HitFadeSeconds.HasValue || t.HitScale.HasValue || t.HitX.HasValue || t.HitY.HasValue || !string.Equals(t.BarPosition, "default", StringComparison.OrdinalIgnoreCase) || Math.Abs(t.BarOffsetX) > 0.01 || Math.Abs(t.BarOffsetY) > 0.01 || Math.Abs(t.BarScale - 100.0) > 0.01 || t.BarHpColor != null || t.BarArmorColor != null || t.BarPulseLowHp || t.BarHpGradient || t.BarScaleY.HasValue || t.BarHpTroughColor != null || t.BarArmorTroughColor != null || t.HideNorth;
			if (!flag2)
			{
				bool flag3;
				switch (t.BarBigPosition)
				{
				case "top":
				case "bottom":
				case "left":
				case "right":
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				flag2 = flag3;
			}
			flag = flag2 || BigBarDiffers(t) || Math.Abs((t.BarBigScale ?? 100.0) - 100.0) > 0.01 || Math.Abs((t.BarBigScaleY ?? 100.0) - 100.0) > 0.01 || t.BarFrameColor != null || t.BarBigFrameColor != null || t.BarKitNoTint || t.BarBigKitNoTint || MinimapBarFxService.Requested(t) || BarSplitRequested(t) || MinimapBarIconService.Requested(t) || MinimapBorderService.Requested(t) || MinimapGpsService.GfxRequested(t.Gps);
		}
		return flag;
	}

	private static BarColors SmallBarColors(MinimapTweaks t)
	{
		return new BarColors(t.BarHpColor, t.BarArmorColor, t.BarHpTroughColor, t.BarArmorTroughColor);
	}

	private static BarColors BigBarColors(MinimapTweaks t)
	{
		if (!t.BarBigOwn)
		{
			return SmallBarColors(t);
		}
		return new BarColors(t.BarBigHpColor, t.BarBigArmorColor, t.BarBigHpTroughColor, t.BarBigArmorTroughColor);
	}

	private static bool BigBarDiffers(MinimapTweaks t)
	{
		if (t.BarBigOwn)
		{
			return BigBarColors(t) != SmallBarColors(t);
		}
		return false;
	}

	private static string ByMapType(string small, string big)
	{
		return "if(this.mapType == 1)\n      {\n      " + small + "\n      }\n      else\n      {\n      " + big + "\n      }";
	}

	public static string Apply(string asText, MinimapTweaks t, List<string> notes, out bool changed)
	{
		string a = asText;
		asText = StripPrevious(asText);
		if (t.Digits)
		{
			asText = ApplyDigits(asText, t, notes);
		}
		if (t.DamagePopup || t.HealPopup || t.ArmorPopup)
		{
			asText = ApplyPopups(asText, t, notes);
		}
		if (!string.IsNullOrWhiteSpace(t.CustomText))
		{
			asText = ApplyCustomText(asText, t, notes);
		}
		asText = ApplyLowHp(asText, t, notes);
		asText = ApplyHitTuning(asText, t, notes);
		asText = ApplyBarStyle(asText, t, notes);
		asText = ApplyBarFlatColor(asText, t, notes);
		asText = ApplyBarFrameColor(asText, t, notes);
		asText = ApplyBarGradient(asText, t, notes);
		asText = ApplyBarPosition(asText, t, notes);
		asText = ApplyBarCosmetics(asText, t, notes);
		asText = ApplyBarSplit(asText, t, notes);
		asText = ApplyBarFx(asText, t, notes);
		asText = ApplyBorderFx(asText, t, notes);
		asText = ApplyBigBarShadowFit(asText, t, notes);
		asText = ApplyGps(asText, t, notes);
		asText = ApplyAuthorHud(asText, notes);
		changed = !string.Equals(a, asText, StringComparison.Ordinal);
		return asText;
	}

	private static string Block(string name, string body)
	{
		return $"var __mg{name}_beg = 0;\n      var __mg{name}_tag = \"__MGTWEAK__\";\n{body}\n      var __mg{name}_end = 0;";
	}

	private static string StripPrevious(string s)
	{
		s = Regex.Replace(s, "[ \\t]*var __mg\\w+_beg = 0;[\\s\\S]*?var __mg\\w+_end = 0;\\r?\\n?", "");
		s = Regex.Replace(s, "[ \\t]*var __mg\\w+ = [^\\n]*\\n", "");
		return s;
	}

	private static string F(double v)
	{
		return v.ToString("0.###", CultureInfo.InvariantCulture);
	}

	private static double NormDeg(double deg)
	{
		if (!double.IsFinite(deg))
		{
			return 0.0;
		}
		double num = Math.Round(Math.IEEERemainder(deg, 360.0), 1);
		if (num != -180.0)
		{
			return num;
		}
		return 180.0;
	}

	private static (int r, int g, int b) Hex(string? hex, (int, int, int) fallback)
	{
		if (string.IsNullOrWhiteSpace(hex))
		{
			return fallback;
		}
		string text = hex.TrimStart('#');
		if (text.Length != 6)
		{
			return fallback;
		}
		try
		{
			return (r: Convert.ToInt32(text.Substring(0, 2), 16), g: Convert.ToInt32(text.Substring(2, 2), 16), b: Convert.ToInt32(text.Substring(4, 2), 16));
		}
		catch
		{
			return fallback;
		}
	}

	private static IEnumerable<string> FontLines(string field, string embedName, string varSuffix)
	{
		string v = "__mgF" + varSuffix;
		yield return $"var {v} = {field}.getTextFormat();";
		yield return v + ".font = \"" + embedName + "\";";
		yield return field + ".embedFonts = true;";
		yield return field + ".setNewTextFormat(" + v + ");";
		yield return field + ".setTextFormat(" + v + ");";
	}

	private static string HexNum(string? hex, string fallback = "0xFFFFFF")
	{
		if (string.IsNullOrWhiteSpace(hex))
		{
			return fallback;
		}
		string text = hex.TrimStart('#');
		if (text.Length != 6)
		{
			return fallback;
		}
		return "0x" + text.ToUpperInvariant();
	}

	private static (int start, int end) FindFnBody(string s, string fnSignature)
	{
		int num = s.IndexOf(fnSignature, StringComparison.Ordinal);
		if (num < 0)
		{
			return (start: -1, end: -1);
		}
		int num2 = s.IndexOf('{', num);
		if (num2 < 0)
		{
			return (start: -1, end: -1);
		}
		int num3 = 0;
		int i;
		for (i = num2; i < s.Length; i++)
		{
			if (s[i] == '{')
			{
				num3++;
			}
			else if (s[i] == '}')
			{
				num3--;
				if (num3 == 0)
				{
					break;
				}
			}
		}
		if (num3 != 0)
		{
			return (start: -1, end: -1);
		}
		return (start: num2, end: i);
	}

	private static List<(int start, int end)> FindAllFnBodies(string s, string fnSignature)
	{
		List<(int, int)> list = new List<(int, int)>();
		int num = 0;
		while (num < s.Length)
		{
			int num2 = s.IndexOf(fnSignature, num, StringComparison.Ordinal);
			if (num2 < 0)
			{
				break;
			}
			int num3 = s.IndexOf('{', num2);
			if (num3 < 0)
			{
				break;
			}
			int num4 = 0;
			int i;
			for (i = num3; i < s.Length; i++)
			{
				if (s[i] == '{')
				{
					num4++;
				}
				else if (s[i] == '}')
				{
					num4--;
					if (num4 == 0)
					{
						break;
					}
				}
			}
			if (num4 != 0)
			{
				break;
			}
			list.Add((num3, i));
			num = i + 1;
		}
		list.Reverse();
		return list;
	}

	private static List<int> AllIndexes(string s, string needle)
	{
		List<int> list = new List<int>();
		int num = 0;
		while (num < s.Length)
		{
			int num2 = s.IndexOf(needle, num, StringComparison.Ordinal);
			if (num2 < 0)
			{
				break;
			}
			list.Add(num2);
			num = num2 + needle.Length;
		}
		list.Reverse();
		return list;
	}

	private static string ReplaceFnBody(string s, string fnSignature, string newBody, List<string> notes)
	{
		List<(int, int)> list = FindAllFnBodies(s, fnSignature);
		if (list.Count == 0)
		{
			notes.Add("[Минимапа] Функция не найдена: " + fnSignature);
			return s;
		}
		foreach (var item3 in list)
		{
			int item = item3.Item1;
			int item2 = item3.Item2;
			s = s.Substring(0, item) + "{\n" + newBody + "\n   }" + s.Substring(item2 + 1);
		}
		return s;
	}

	private static string InsertAtFnEnd(string s, string fnSignature, string code, List<string> notes)
	{
		List<(int, int)> list = FindAllFnBodies(s, fnSignature);
		if (list.Count == 0)
		{
			notes.Add("[Минимапа] Функция не найдена: " + fnSignature);
			return s;
		}
		foreach (var item2 in list)
		{
			int item = item2.Item2;
			s = s.Substring(0, item) + "      " + code + "\n   " + s.Substring(item);
		}
		return s;
	}

	private static string InsertAtFnStart(string s, string fnSignature, string code, List<string> notes)
	{
		List<(int, int)> list = FindAllFnBodies(s, fnSignature);
		if (list.Count == 0)
		{
			notes.Add("[Минимапа] Функция не найдена: " + fnSignature);
			return s;
		}
		foreach (var item2 in list)
		{
			int item = item2.Item1;
			s = s.Substring(0, item + 1) + "\n      " + code + s.Substring(item + 1);
		}
		return s;
	}

	private static string InsertAfterAnchor(string s, string anchor, string code, List<string> notes, string what)
	{
		List<int> list = AllIndexes(s, anchor);
		if (list.Count == 0)
		{
			notes.Add("[Минимапа] " + what + ": якорь не найден, пропущено.");
			return s;
		}
		foreach (int item in list)
		{
			int num = item + anchor.Length;
			s = s.Substring(0, num) + "\n      " + code + s.Substring(num);
		}
		return s;
	}

	private static string ApplyDigits(string s, MinimapTweaks t, List<string> notes)
	{
		if (!s.Contains("distanceToSurfaceTF.text = newHealthValue") && !s.Contains("distanceToSurfaceTF.text = this.currentHealthValue"))
		{
			s = InsertAtFnStart(s, "function SET_PLAYER_HEALTH(", Block("DigH", "this.DEPTHGUAGE.distanceToSurfaceTF.text = newHealthValue;"), notes);
			s = InsertAfterAnchor(s, "this.currentHealthValue = newHealthValue;", Block("DigH2", "this.DEPTHGUAGE.distanceToSurfaceTF.text = this.currentHealthValue;"), notes, "Цифры HP (обновление)");
			s = InsertAtFnStart(s, "function SET_PLAYER_ARMOUR(", Block("DigA", "this.DEPTHGUAGE.distanceToFloorTF.text = newArmourValue;"), notes);
			s = InsertAfterAnchor(s, "this.currentArmourValue = newArmourValue;", Block("DigA2", "this.DEPTHGUAGE.distanceToFloorTF.text = this.currentArmourValue;"), notes, "Цифры брони (обновление)");
			string newBody = "      this.DEPTHGUAGE = this.healthContainer.attachMovie(\"depth_bar\",\"depth_bar\",3,{_x:10,_y:103});\n      this.DEPTHGUAGE.distanceToSurfaceTF.text = this.currentHealthValue;\n      this.DEPTHGUAGE.distanceToFloorTF.text = this.currentArmourValue;\n      this.DEPTHGUAGE.depgthRedBG._visible = false;";
			s = ReplaceFnBody(s, "function SHOW_DEPTH()", newBody, notes);
			s = ReplaceFnBody(s, "function SET_DEPTH(distanceToSurface, distanceToFloor, isMetric, warning)", "      this.SHOW_DEPTH();", notes);
			s = ReplaceFnBody(s, "function HIDE_DEPTH()", "      this.SHOW_DEPTH();", notes);
			if (FindFnBody(s, "function SETUP_HEALTH_ARMOUR(").start >= 0)
			{
				var (num, num2) = FindFnBody(s, "function SETUP_HEALTH_ARMOUR(");
				if (!s.Substring(num, num2 - num + 1).Contains("attachMovie(\"depth_bar\""))
				{
					s = InsertAtFnEnd(s, "function SETUP_HEALTH_ARMOUR(", Block("DigS", "this.SHOW_DEPTH();"), notes);
				}
			}
		}
		string text = $"{{_x:{F(t.DigitsX)},_y:{F(t.DigitsY)},_xscale:{F(t.DigitsScale)},_yscale:{F(t.DigitsScale)}}}";
		s = Regex.Replace(s, "attachMovie\\(\"depth_bar\",\"depth_bar\",3,\\{[^}]*\\}\\)", "attachMovie(\"depth_bar\",\"depth_bar\",3," + text + ")");
		List<string> list = new List<string>
		{
			"for(var __mgK in this.DEPTHGUAGE)",
			"{",
			"   if(typeof this.DEPTHGUAGE[__mgK] == \"movieclip\")",
			"   {",
			"      this.DEPTHGUAGE[__mgK]._visible = false;",
			"   }",
			"}",
			"this.DEPTHGUAGE.distanceToSurfaceTF.border = false;",
			"this.DEPTHGUAGE.distanceToSurfaceTF.background = false;",
			"this.DEPTHGUAGE.distanceToFloorTF.border = false;",
			"this.DEPTHGUAGE.distanceToFloorTF.background = false;",
			"this.DEPTHGUAGE.distanceToSurfaceTF.autoSize = \"left\";",
			"this.DEPTHGUAGE.distanceToFloorTF.autoSize = \"left\";",
			"this.DEPTHGUAGE.distanceToSurfaceTF._x = " + F(t.DigitsHpDx) + ";",
			"this.DEPTHGUAGE.distanceToSurfaceTF._y = " + F(t.DigitsHpDy) + ";",
			"this.DEPTHGUAGE.distanceToFloorTF._x = " + F(t.DigitsArmorDx) + ";",
			"this.DEPTHGUAGE.distanceToFloorTF._y = " + F(t.DigitsArmorDy) + ";"
		};
		double num3 = NormDeg(t.DigitsHpRot);
		double num4 = NormDeg(t.DigitsArmorRot);
		if (num3 != 0.0)
		{
			list.Add("this.DEPTHGUAGE.distanceToSurfaceTF._rotation = " + F(num3) + ";");
		}
		if (num4 != 0.0)
		{
			list.Add("this.DEPTHGUAGE.distanceToFloorTF._rotation = " + F(num4) + ";");
		}
		if (t.DigitsSmallOff)
		{
			list.Add("if(this.mapType == 1)");
			list.Add("{");
			list.Add("   this.DEPTHGUAGE._visible = false;");
			list.Add("   this.DEPTHGUAGE._x = 9999;");
			list.Add("}");
		}
		bool flag;
		switch (t.DigitsBigMode)
		{
		case "inside":
		case "above":
		case "below":
		case "beside":
		case "free":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		string bigMode = (flag ? t.DigitsBigMode : null);
		double num5 = Math.Clamp(t.DigitsBigScale, 0.0, 400.0);
		double v = NormDeg(t.DigitsBigHpRot);
		double v2 = NormDeg(t.DigitsBigArRot);
		list.Add("if(this.mapType != 1)");
		list.Add("{");
		string g;
		if (bigMode == "free" && num5 > 0.01)
		{
			list.Add("   var __mgBigOk = false;");
			list.Add("   var __mgBb = this.HEALTH_ARMOUR_BAR_MC != undefined ? this.HEALTH_ARMOUR_BAR_MC.getBounds(this.healthContainer) : undefined;");
			list.Add("   if(__mgBb != undefined)");
			list.Add("   {");
			list.Add("      var __mgBw = __mgBb.xMax - __mgBb.xMin;");
			list.Add("      var __mgBh = __mgBb.yMax - __mgBb.yMin;");
			list.Add("      if(__mgBw > 0.3 && __mgBh > 0.3 && (__mgBw > 4 || __mgBh > 4))");
			list.Add("      {");
			list.Add("         var __mgBs = Math.min(400, " + F(num5) + " * Math.min(__mgBw, __mgBh));");
			list.Add("         var __mgBk = __mgBs / 100;");
			list.Add("         this.DEPTHGUAGE._x = __mgBb.xMin;");
			list.Add("         this.DEPTHGUAGE._y = __mgBb.yMin;");
			list.Add("         this.DEPTHGUAGE._xscale = __mgBs;");
			list.Add("         this.DEPTHGUAGE._yscale = __mgBs;");
			list.Add("         var __mgTh = this.DEPTHGUAGE.distanceToSurfaceTF;");
			list.Add("         var __mgTa = this.DEPTHGUAGE.distanceToFloorTF;");
			list.Add("         __mgTh.autoSize = \"left\";");
			list.Add("         __mgTa.autoSize = \"left\";");
			list.Add("         __mgTh._x = (" + F(Math.Clamp(t.DigitsBigHpFx, -20.0, 20.0)) + " * __mgBw) / __mgBk;");
			list.Add("         __mgTh._y = (" + F(Math.Clamp(t.DigitsBigHpFy, -20.0, 20.0)) + " * __mgBh) / __mgBk;");
			list.Add("         __mgTa._x = (" + F(Math.Clamp(t.DigitsBigArFx, -20.0, 20.0)) + " * __mgBw) / __mgBk;");
			list.Add("         __mgTa._y = (" + F(Math.Clamp(t.DigitsBigArFy, -20.0, 20.0)) + " * __mgBh) / __mgBk;");
			list.Add("         __mgTh._rotation = " + F(v) + ";");
			list.Add("         __mgTa._rotation = " + F(v2) + ";");
			list.Add("         this.DEPTHGUAGE._visible = true;");
			list.Add("         __mgBigOk = true;");
			list.Add("      }");
			list.Add("   }");
			list.Add("   if(!__mgBigOk)");
			list.Add("   {");
			list.Add("      this.DEPTHGUAGE._visible = false;");
			list.Add("      this.DEPTHGUAGE._x = 9999;");
			list.Add("   }");
		}
		else if (bigMode != null && bigMode != "free" && num5 > 0.01)
		{
			g = F(t.DigitsBigGap);
			list.Add("   var __mgBigOk = false;");
			list.Add("   var __mgBb = this.HEALTH_ARMOUR_BAR_MC != undefined ? this.HEALTH_ARMOUR_BAR_MC.getBounds(this.healthContainer) : undefined;");
			list.Add("   if(__mgBb != undefined)");
			list.Add("   {");
			list.Add("      var __mgBw = __mgBb.xMax - __mgBb.xMin;");
			list.Add("      var __mgBh = __mgBb.yMax - __mgBb.yMin;");
			list.Add("      if(__mgBh > 4 && __mgBw > 0.3 && __mgBw < __mgBh)");
			list.Add("      {");
			list.Add("         var __mgBs = Math.min(400, " + F(num5) + " * __mgBw);");
			list.Add("         var __mgBk = __mgBs / 100;");
			list.Add("         this.DEPTHGUAGE._x = __mgBb.xMin;");
			list.Add("         this.DEPTHGUAGE._y = __mgBb.yMin;");
			list.Add("         this.DEPTHGUAGE._xscale = __mgBs;");
			list.Add("         this.DEPTHGUAGE._yscale = __mgBs;");
			list.Add("         var __mgTh = this.DEPTHGUAGE.distanceToSurfaceTF;");
			list.Add("         var __mgTa = this.DEPTHGUAGE.distanceToFloorTF;");
			if (bigMode == "inside")
			{
				list.Add("         __mgTh.autoSize = \"center\";");
				list.Add("         __mgTa.autoSize = \"center\";");
				list.Add("         __mgTh._x = (__mgBw / 2) / __mgBk - __mgTh._width / 2;");
				list.Add("         __mgTa._x = (__mgBw / 2) / __mgBk - __mgTa._width / 2;");
			}
			else
			{
				list.Add("         var __mgLeftBar = (__mgBb.xMin + __mgBb.xMax) / 2 < 95;");
				list.Add("         __mgTh.autoSize = __mgLeftBar ? \"left\" : \"right\";");
				list.Add("         __mgTa.autoSize = __mgLeftBar ? \"left\" : \"right\";");
				list.Add($"         __mgTh._x = __mgLeftBar ? (__mgBw + {g} * __mgBw) / __mgBk - 2 : (-{g} * __mgBw) / __mgBk - __mgTh._width + 2;");
				list.Add($"         __mgTa._x = __mgLeftBar ? (__mgBw + {g} * __mgBw) / __mgBk - 2 : (-{g} * __mgBw) / __mgBk - __mgTa._width + 2;");
			}
			if (num3 != 0.0)
			{
				list.Add("         __mgTh._rotation = 0;");
			}
			if (num4 != 0.0)
			{
				list.Add("         __mgTa._rotation = 0;");
			}
			list.Add("         __mgTh._y = (0.25 * __mgBh) / __mgBk - __mgTh._height / 2;");
			list.Add("         __mgTa._y = (0.75 * __mgBh) / __mgBk - __mgTa._height / 2;");
			list.Add("         this.DEPTHGUAGE._visible = true;");
			list.Add("         __mgBigOk = true;");
			list.Add("      }");
			list.Add("      else if(__mgBw > 4 && __mgBh > 0.3 && __mgBh < __mgBw)");
			list.Add("      {");
			list.Add("         var __mgBs = Math.min(400, " + F(num5) + " * __mgBh);");
			list.Add("         var __mgBk = __mgBs / 100;");
			list.Add("         this.DEPTHGUAGE._x = __mgBb.xMin;");
			list.Add("         this.DEPTHGUAGE._y = __mgBb.yMin;");
			list.Add("         this.DEPTHGUAGE._xscale = __mgBs;");
			list.Add("         this.DEPTHGUAGE._yscale = __mgBs;");
			list.Add("         var __mgTh = this.DEPTHGUAGE.distanceToSurfaceTF;");
			list.Add("         var __mgTa = this.DEPTHGUAGE.distanceToFloorTF;");
			if (num3 != 0.0)
			{
				list.Add("         __mgTh._rotation = 0;");
			}
			if (num4 != 0.0)
			{
				list.Add("         __mgTa._rotation = 0;");
			}
			list.Add("         __mgTh.autoSize = \"center\";");
			list.Add("         __mgTa.autoSize = \"center\";");
			list.Add("         __mgTh._x = (" + F(Math.Clamp(t.DigitsBigHpFx, -1.0, 2.0)) + " * __mgBw) / __mgBk - __mgTh._width / 2;");
			list.Add("         __mgTa._x = (" + F(Math.Clamp(t.DigitsBigArFx, -1.0, 2.0)) + " * __mgBw) / __mgBk - __mgTa._width / 2;");
			list.Add("         __mgTh._y = " + Y("__mgTh") + ";");
			list.Add("         __mgTa._y = " + Y("__mgTa") + ";");
			list.Add("         this.DEPTHGUAGE._visible = true;");
			list.Add("         __mgBigOk = true;");
			list.Add("      }");
			list.Add("   }");
			list.Add("   if(!__mgBigOk)");
			list.Add("   {");
			list.Add("      this.DEPTHGUAGE._visible = false;");
			list.Add("      this.DEPTHGUAGE._x = 9999;");
			list.Add("   }");
		}
		else
		{
			list.Add("   this.DEPTHGUAGE._visible = false;");
			list.Add("   this.DEPTHGUAGE._x = 9999;");
		}
		list.Add("}");
		List<string> list2 = DigitColorLines(t.DigitsHpColor, t.DigitsArmorColor);
		if (t.DigitsBigOwn && (t.DigitsBigHpColor != t.DigitsHpColor || t.DigitsBigArmorColor != t.DigitsArmorColor))
		{
			list.Add("if(this.mapType == 1)");
			list.Add("{");
			list.AddRange(list2.Select((string x) => "   " + x));
			list.Add("}");
			list.Add("else");
			list.Add("{");
			list.AddRange(from x in DigitColorLines(t.DigitsBigHpColor, t.DigitsBigArmorColor)
				select "   " + x);
			list.Add("}");
		}
		else
		{
			list.AddRange(list2);
		}
		if (list.Count > 0)
		{
			string text2 = Block("DigStyle", "      " + string.Join("\n      ", list));
			s = Regex.Replace(s, "(this\\.DEPTHGUAGE = this\\.healthContainer\\.attachMovie\\(\"depth_bar\"[^;]*;)", "$1\n      " + text2.Replace("$", "$$"));
		}
		s = HideAuthorDigits(s, notes, t.DigitsSmallOff);
		return s;
		static List<string> DigitColorLines(string? hp, string? ar)
		{
			List<string> list3 = new List<string>();
			if (hp != null)
			{
				list3.Add("this.DEPTHGUAGE.distanceToSurfaceTF.textColor = " + HexNum(hp) + ";");
			}
			if (ar != null)
			{
				list3.Add("this.DEPTHGUAGE.distanceToFloorTF.textColor = " + HexNum(ar) + ";");
			}
			return list3;
		}
		string Y(string tf)
		{
			return bigMode switch
			{
				"inside" => "(__mgBh / 2) / __mgBk - " + tf + "._height / 2", 
				"above" => yAbove(tf), 
				"below" => yBelow(), 
				_ => $"(__mgBb.yMin < 60 ? {yBelow()} : {yAbove(tf)})", 
			};
		}
		string yAbove(string tf)
		{
			return $"(-{g} * __mgBh) / __mgBk - {tf}._height + 2";
		}
		string yBelow()
		{
			return "(__mgBh + " + g + " * __mgBh) / __mgBk - 2";
		}
	}

	private static string HideAuthorDigits(string s, List<string> notes, bool bigOnly = false)
	{
		string text = (bigOnly ? "if(this.HEALTH_ARMOUR_ABILITY != undefined && this.mapType != 1)\n" : "if(this.HEALTH_ARMOUR_ABILITY != undefined)\n") + "      {\n         " + Kill("healthNum", "HEALTHNUM") + "\n         " + Kill("armourNum", "ARMOURNUM") + "\n      }";
		return InsertAtFnEnd(s, "function SETUP_HEALTH_ARMOUR(", Block("AuthNum", "      " + text), notes);
		static string Kill(string name, string field)
		{
			return "if(typeof this.HEALTH_ARMOUR_ABILITY." + name + ".text == \"string\")\n         {\n            this.HEALTH_ARMOUR_ABILITY." + name + ".text = \"\";\n            this.HEALTH_ARMOUR_ABILITY." + name + "._visible = false;\n            this." + field + " = undefined;\n         }";
		}
	}

	private static string PopupBlock(string name, int depth, string deltaExpr, bool dmgOn, string dmgColor, bool healOn, string healColor, double x, double y, double size, double secs, double? rot = null)
	{
		string text = F(size / 18.0 * 100.0);
		double num;
		if (rot.HasValue)
		{
			double valueOrDefault = rot.GetValueOrDefault();
			if (double.IsFinite(valueOrDefault))
			{
				num = Math.Clamp(valueOrDefault, -180.0, 180.0);
				goto IL_0058;
			}
		}
		num = 0.0;
		goto IL_0058;
		IL_0058:
		double num2 = num;
		string text2 = ((Math.Abs(num2) > 0.01) ? ("            __mgPop._rotation = " + F(num2) + ";\n") : "");
		return "if(this.healthContainer != undefined)\n      {\n         var __mgDelta = " + deltaExpr + ";\n         var __mgShow = 0;\n         if(__mgDelta > 0 && __mgDelta <= 100 && " + (dmgOn ? "true" : "false") + ")\n         {\n            __mgShow = 1;\n         }\n         if(__mgDelta < 0 && __mgDelta >= -100 && " + (healOn ? "true" : "false") + ")\n         {\n            __mgShow = 2;\n         }\n         if(__mgShow > 0)\n         {\n            com.rockstargames.ui.tweenStar.TweenStarLite.removeTweenOf(this.healthContainer." + name + ");\n            this.healthContainer." + name + ".removeMovieClip();\n" + $"            var __mgPop = this.healthContainer.attachMovie(\"depth_bar\",\"{name}\",{depth},{{_x:{F(x)},_y:{F(y)},_xscale:{text},_yscale:{text}}});\n" + "            var __mgRise = 8;\n            if(this.mapType != 1 && this.HEALTH_ARMOUR_BAR_MC != undefined)\n            {\n               var __mgBigB = this.HEALTH_ARMOUR_BAR_MC;\n               __mgPop._x = __mgBigB._x + (" + F(x) + " - 6) * __mgBigB._xscale / 100;\n               __mgPop._y = __mgBigB._y + (" + F(y) + " - 126) * __mgBigB._yscale / 100;\n               __mgPop._xscale = " + text + " * __mgBigB._xscale / 100;\n               __mgPop._yscale = " + text + " * __mgBigB._yscale / 100;\n               __mgRise = 8 * __mgBigB._yscale / 100;\n            }\n" + text2 + "            for(var __mgK in __mgPop)\n            {\n               if(typeof __mgPop[__mgK] == \"movieclip\")\n               {\n                  __mgPop[__mgK]._visible = false;\n               }\n            }\n            __mgPop.distanceToFloorTF.text = \"\";\n            __mgPop.distanceToFloorTF.border = false;\n            __mgPop.distanceToFloorTF.background = false;\n            __mgPop.distanceToSurfaceTF.border = false;\n            __mgPop.distanceToSurfaceTF.background = false;\n            __mgPop.distanceToSurfaceTF.autoSize = \"left\";\n            __mgPop.distanceToSurfaceTF._x = 0;\n            __mgPop.distanceToSurfaceTF._y = 0;\n            __mgPop._alpha = 100;\n            if(__mgShow == 1)\n            {\n               __mgPop.distanceToSurfaceTF.textColor = " + dmgColor + ";\n               __mgPop.distanceToSurfaceTF.text = \"-\" + __mgDelta;\n            }\n            else\n            {\n               __mgPop.distanceToSurfaceTF.textColor = " + healColor + ";\n               __mgPop.distanceToSurfaceTF.text = \"+\" + (- __mgDelta);\n            }\n            com.rockstargames.ui.tweenStar.TweenStarLite.to(__mgPop," + F(secs) + ",{_alpha:0,_y:__mgPop._y - __mgRise});\n         }\n      }";
	}

	private static string ApplyPopups(string s, MinimapTweaks t, List<string> notes)
	{
		if (t.DamagePopup || t.HealPopup)
		{
			string text = PopupBlock("mgPopMC", 41, "Math.round(this.currentHealthValue - newHealthValue)", t.DamagePopup, HexNum(t.DamageColor, "0xFF4040"), t.HealPopup, HexNum(t.HealColor, "0x34D399"), t.PopupX, t.PopupY, t.PopupSize, t.PopupSeconds, t.PopupRot);
			s = InsertBeforeAnchor(s, "this.currentHealthValue = newHealthValue;", Block("Pop", "      " + text), notes, "Всплывающий урон (HP)");
		}
		if (t.ArmorPopup)
		{
			string text2 = PopupBlock("mgPopArMC", 42, "Math.round(this.currentArmourValue - newArmourValue)", dmgOn: true, HexNum(t.ArmorPopupColor, "0x60A5FA"), healOn: false, "0x34D399", t.ArmorPopupX, t.ArmorPopupY, t.PopupSize, t.PopupSeconds, t.ArmorPopupRot);
			s = InsertBeforeAnchor(s, "this.currentArmourValue = newArmourValue;", Block("PopAr", "      " + text2), notes, "Всплывающий урон (броня)");
		}
		return s;
	}

	private static string InsertBeforeAnchor(string s, string anchor, string code, List<string> notes, string what)
	{
		List<int> list = AllIndexes(s, anchor);
		if (list.Count == 0)
		{
			notes.Add("[Минимапа] " + what + ": якорь не найден, пропущено.");
			return s;
		}
		foreach (int item in list)
		{
			s = s.Substring(0, item) + code + "\n      " + s.Substring(item);
		}
		return s;
	}

	private static string ApplyAuthorHud(string s, List<string> notes)
	{
		string body = "if(this.HEALTH_ARMOUR_ABILITY != undefined)\n      {\n         if(typeof this.HEALTH_ARMOUR_ABILITY.healthHitMC.text == \"string\")\n         {\n            this.HEALTH_ARMOUR_ABILITY.healthHitMC.text = \"\";\n            this.HEALTHHITMC = undefined;\n         }\n         if(typeof this.HEALTH_ARMOUR_ABILITY.armourHitMC.text == \"string\")\n         {\n            this.HEALTH_ARMOUR_ABILITY.armourHitMC.text = \"\";\n            this.ARMOURHITMC = undefined;\n         }\n      }";
		s = InsertAtFnEnd(s, "function SETUP_HEALTH_ARMOUR(", Block("AuthHud", body), notes);
		s = InsertAtFnEnd(s, "function SET_HEALTH_DAMAGE_VISIBLE(", Block("AuthHudHitHp", Mute("healthHitMC")), notes);
		s = InsertAtFnEnd(s, "function SET_ARMOUR_DAMAGE_VISIBLE(", Block("AuthHudHitAr", Mute("armourHitMC")), notes);
		return s;
		static string Mute(string name)
		{
			return "if(this.HEALTH_ARMOUR_ABILITY != undefined)\n      {\n         if(typeof this.HEALTH_ARMOUR_ABILITY." + name + ".text == \"string\")\n         {\n            this.HEALTH_ARMOUR_ABILITY." + name + ".text = \"\";\n         }\n      }";
		}
	}

	internal static string CustomTextValue(string? raw)
	{
		return new string((raw ?? "").Replace("\\", "").Replace("\"", "").Replace("\r", " ")
			.Replace("\n", " ")
			.Take(32)
			.ToArray()).Trim();
	}

	private static string ApplyCustomText(string s, MinimapTweaks t, List<string> notes)
	{
		string text = CustomTextValue(t.CustomText);
		if (text.Length == 0)
		{
			return s;
		}
		double v = Math.Clamp(t.CustomTextScale, 20.0, 400.0);
		string text2 = $"{{_x:{F(t.CustomTextX)},_y:{F(t.CustomTextY)},_xscale:{F(v)},_yscale:{F(v)}}}";
		string body = "if(this.healthContainer != undefined)\n      {\n         this.healthContainer.mgTxtMC.removeMovieClip();\n" + $"         var __mgTxt = this.healthContainer.attachMovie(\"{"mgTxtBar"}\",\"mgTxtMC\",43,{text2});\n" + "         if(__mgTxt == undefined)\n         {\n            __mgTxt = this.healthContainer.attachMovie(\"depth_bar\",\"mgTxtMC\",43," + text2 + ");\n         }\n         for(var __mgK in __mgTxt)\n         {\n            if(typeof __mgTxt[__mgK] == \"movieclip\")\n            {\n               __mgTxt[__mgK]._visible = false;\n            }\n         }\n         __mgTxt.distanceToFloorTF.text = \"\";\n         __mgTxt.distanceToFloorTF.border = false;\n         __mgTxt.distanceToFloorTF.background = false;\n         __mgTxt.distanceToSurfaceTF.border = false;\n         __mgTxt.distanceToSurfaceTF.background = false;\n         __mgTxt.distanceToSurfaceTF.autoSize = \"left\";\n         __mgTxt.distanceToSurfaceTF._x = 0;\n         __mgTxt.distanceToSurfaceTF._y = 0;\n         __mgTxt.distanceToSurfaceTF.textColor = " + HexNum(t.CustomTextColor) + ";\n         __mgTxt.distanceToSurfaceTF.text = \"" + text + "\";\n      }";
		return InsertAtFnEnd(s, "function SETUP_HEALTH_ARMOUR(", Block("Txt", body), notes);
	}

	private static string ApplyLowHp(string s, MinimapTweaks t, List<string> notes)
	{
		int? lowHpThreshold = t.LowHpThreshold;
		if (lowHpThreshold.HasValue)
		{
			int valueOrDefault = lowHpThreshold.GetValueOrDefault();
			valueOrDefault = Math.Clamp(valueOrDefault, 1, 99);
			string text = s;
			s = s.Replace("newHealthValue <= 25", $"newHealthValue <= {valueOrDefault}");
			s = s.Replace("newHealthValue > 25", $"newHealthValue > {valueOrDefault}");
			if ((object)text == s || text == s)
			{
				notes.Add("[Минимапа] Порог «мало HP»: стоковые сравнения не найдены (мод уже менял порог?).");
			}
		}
		if (t.LowHpColor != null)
		{
			(int r, int g, int b) tuple = Hex(t.LowHpColor, (194, 80, 80));
			int item = tuple.r;
			int item2 = tuple.g;
			int item3 = tuple.b;
			string text2 = $"this.colourRed = {{r:{item},g:{item2},b:{item3}}};";
			Match match = new Regex("[^\\r\\n]*setHudColour\\([^)]*HUD_COLOUR_RED\\s*,\\s*this\\.colourRed\\s*\\)\\s*;").Match(s);
			s = ((!match.Success) ? InsertAtFnStart(s, "function SETUP_HEALTH_ARMOUR(", Block("LowHp", text2), notes) : (s.Substring(0, match.Index + match.Length) + "\n            " + Block("LowHp", "            " + text2) + s.Substring(match.Index + match.Length)));
		}
		return s;
	}

	private static string ApplyHitTuning(string s, MinimapTweaks t, List<string> notes)
	{
		int? hitAlpha = t.HitAlpha;
		if (hitAlpha.HasValue)
		{
			int valueOrDefault = hitAlpha.GetValueOrDefault();
			valueOrDefault = Math.Clamp(valueOrDefault, 0, 100);
			if (!s.Contains("healthHitMC._alpha = 75;", StringComparison.Ordinal))
			{
				notes.Add("[Минимапа] Сила хит-вспышки: стоковая строка не найдена.");
			}
			else
			{
				s = s.Replace("healthHitMC._alpha = 75;", $"healthHitMC._alpha = {valueOrDefault};");
			}
		}
		double? hitFadeSeconds = t.HitFadeSeconds;
		if (hitFadeSeconds.HasValue)
		{
			double f = hitFadeSeconds.GetValueOrDefault();
			f = Math.Clamp(f, 0.1, 10.0);
			if (!HitFadeDefault.IsMatch(s))
			{
				notes.Add("[Минимапа] Затухание хит-вспышки: стоковая строка не найдена.");
			}
			else
			{
				s = HitFadeDefault.Replace(s, (Match m) => m.Groups[1].Value + "fadeTime = " + F(f) + ";");
			}
		}
		if (t.HitNoRedTint)
		{
			s = InsertAfterAnchor(s, "this.HEALTH_ARMOUR_BAR_MC = this.HEALTH_ARMOUR_ABILITY.healthArmourMC;", Block("HitTint", "      if(this.HEALTH_ARMOUR_ABILITY.healthHitMC != undefined)\n      {\n         com.rockstargames.ui.utils.Colour.Colourise(this.HEALTH_ARMOUR_ABILITY.healthHitMC,255,255,255,100);\n      }"), notes, "Цвета PNG вспышки");
		}
		hitFadeSeconds = t.HitScale;
		if (hitFadeSeconds.HasValue)
		{
			double valueOrDefault2 = hitFadeSeconds.GetValueOrDefault();
			if (!t.HitArtBaked)
			{
				valueOrDefault2 = Math.Clamp(valueOrDefault2, 10.0, 400.0);
				s = InsertAtFnEnd(s, "function SETUP_HEALTH_ARMOUR(", Block("HitScale", "if(this.HEALTH_ARMOUR_ABILITY.healthHitMC != undefined)\n      {\n         var __mgHit = this.HEALTH_ARMOUR_ABILITY.healthHitMC;\n         if(__mgHit.__mgBaseSx == undefined)\n         {\n            __mgHit.__mgBaseSx = __mgHit._xscale;\n            __mgHit.__mgBaseSy = __mgHit._yscale;\n         }\n         var __mgHb0 = __mgHit.getBounds(__mgHit._parent);\n         __mgHit._xscale = __mgHit.__mgBaseSx * " + F(valueOrDefault2) + " / 100;\n         __mgHit._yscale = __mgHit.__mgBaseSy * " + F(valueOrDefault2) + " / 100;\n         var __mgHb1 = __mgHit.getBounds(__mgHit._parent);\n         __mgHit._x += (__mgHb0.xMin + __mgHb0.xMax - __mgHb1.xMin - __mgHb1.xMax) / 2;\n         __mgHit._y += (__mgHb0.yMin + __mgHb0.yMax - __mgHb1.yMin - __mgHb1.yMax) / 2;\n      }"), notes);
			}
		}
		s = ApplyHitPlacement(s, t, notes);
		s = ApplyHitFadeGuard(s, t, notes);
		return s;
	}

	private static string ApplyHitPlacement(string s, MinimapTweaks t, List<string> notes)
	{
		if (t.HitArtBaked)
		{
			return s;
		}
		double? hitX = t.HitX;
		if (hitX.HasValue)
		{
			double valueOrDefault = hitX.GetValueOrDefault();
			hitX = t.HitY;
			if (hitX.HasValue)
			{
				double valueOrDefault2 = hitX.GetValueOrDefault();
				string text = "if(this.HEALTH_ARMOUR_ABILITY.healthHitMC != undefined && this.healthContainer != undefined)\n      {\n         var __mgHp = this.HEALTH_ARMOUR_ABILITY.healthHitMC;\n         var __mgHpB = __mgHp.getBounds(this.healthContainer);\n         var __mgHpKx = __mgHp._parent._xscale;\n         if(!(__mgHpKx > 0))\n         {\n            __mgHpKx = 100;\n         }\n         var __mgHpKy = __mgHp._parent._yscale;\n         if(!(__mgHpKy > 0))\n         {\n            __mgHpKy = 100;\n         }\n         __mgHp._x += (" + F(valueOrDefault) + " - (__mgHpB.xMin + __mgHpB.xMax) / 2) * 100 / __mgHpKx;\n         __mgHp._y += (" + F(valueOrDefault2) + " - (__mgHpB.yMin + __mgHpB.yMax) / 2) * 100 / __mgHpKy;\n      }";
				return InsertAtFnEnd(s, "function SETUP_HEALTH_ARMOUR(", Block("HitPos", "      " + text), notes);
			}
		}
		return s;
	}

	private static string ApplyHitFadeGuard(string s, MinimapTweaks t, List<string> notes)
	{
		if (!t.HitAlpha.HasValue && !t.HitFadeSeconds.HasValue && !t.HitScale.HasValue)
		{
			return s;
		}
		if (Regex.IsMatch(s, "__mgHitT\\b"))
		{
			return s;
		}
		if (AllIndexes(s, "com.rockstargames.ui.tweenStar.TweenStarLite.removeTweenOf(this.HEALTH_ARMOUR_ABILITY.healthHitMC);").Count != 1 || AllIndexes(s, "this.HEALTH_ARMOUR_ABILITY.healthHitMC._visible = vis;").Count != 1 || AllIndexes(s, "com.rockstargames.ui.tweenStar.TweenStarLite.to(this.HEALTH_ARMOUR_ABILITY.healthHitMC,fadeTime,").Count != 1)
		{
			notes.Add("[Минимапа] Затухание вспышки: разметка SET_HEALTH_DAMAGE_VISIBLE не стоковая, защита от обрыва пропущена.");
			return s;
		}
		s = s.Replace("com.rockstargames.ui.tweenStar.TweenStarLite.to(this.HEALTH_ARMOUR_ABILITY.healthHitMC,fadeTime,", "this.HEALTH_ARMOUR_ABILITY.healthHitMC.__mgHitT = getTimer() + (fadeTime + 0.25) * 1000;\n            com.rockstargames.ui.tweenStar.TweenStarLite.to(this.HEALTH_ARMOUR_ABILITY.healthHitMC,fadeTime,");
		s = s.Replace("com.rockstargames.ui.tweenStar.TweenStarLite.removeTweenOf(this.HEALTH_ARMOUR_ABILITY.healthHitMC);", Guard("com.rockstargames.ui.tweenStar.TweenStarLite.removeTweenOf(this.HEALTH_ARMOUR_ABILITY.healthHitMC);"));
		s = s.Replace("this.HEALTH_ARMOUR_ABILITY.healthHitMC._visible = vis;", Guard("this.HEALTH_ARMOUR_ABILITY.healthHitMC._visible = vis;"));
		return s;
		static string Guard(string line)
		{
			return "if(vis == true || this.HEALTH_ARMOUR_ABILITY.healthHitMC.__mgHitT == undefined || getTimer() >= this.HEALTH_ARMOUR_ABILITY.healthHitMC.__mgHitT)\n         {\n            " + line + "\n         }";
		}
	}

	private static string ApplyBarStyle(string s, MinimapTweaks t, List<string> notes)
	{
		BarColors barColors = KitNeutral(SmallBarColors(t), t.BarKitNoTint);
		BarColors barColors2 = KitNeutral(BigBarColors(t), t.BarBigOwn ? t.BarBigKitNoTint : t.BarKitNoTint);
		bool flag = BigBarDiffers(t) || barColors != barColors2;
		bool flag2 = barColors.Hp != null || barColors.Ar != null || (flag && (barColors2.Hp != null || barColors2.Ar != null));
		double num = Math.Clamp(t.BarScale, 30.0, 200.0);
		double num2 = Math.Clamp(t.BarScaleY ?? t.BarScale, 30.0, 200.0);
		bool hasValue = SmallBarGroupScale(t).HasValue;
		bool barPulseLowHp = t.BarPulseLowHp;
		if (!flag2 && !hasValue && !barPulseLowHp)
		{
			return s;
		}
		List<string> list = new List<string> { "var __mgBarMC = this.HEALTH_ARMOUR_BAR_MC;", "if(__mgBarMC != undefined)", "{" };
		if (flag)
		{
			list.Add("   " + ByMapType(ColourLines(barColors), ColourLines(barColors2)));
		}
		else if (flag2)
		{
			list.Add("   " + ColourLines(barColors));
		}
		if (hasValue)
		{
			string value = F(num / 100.0);
			string value2 = F(num2 / 100.0);
			list.Add("   if(this.mapType == 1)");
			list.Add("   {");
			list.Add("      __mgBarMC._xscale = " + F(num) + ";");
			list.Add("      __mgBarMC._yscale = " + F(num2) + ";");
			string[] array = new string[3] { "bar_bg", "abilityMC", "airMC" };
			foreach (string text in array)
			{
				list.Add("      if(this.HEALTH_ARMOUR_ABILITY." + text + " != undefined)");
				list.Add("      {");
				list.Add($"         var __mgSz_{text} = this.HEALTH_ARMOUR_ABILITY.{text};");
				list.Add($"         __mgSz_{text}._xscale = {F(num)};");
				list.Add($"         __mgSz_{text}._yscale = {F(num2)};");
				list.Add($"         __mgSz_{text}._x = __mgBarMC._x + (__mgSz_{text}._x - __mgBarMC._x) * {value};");
				list.Add($"         __mgSz_{text}._y = __mgBarMC._y + (__mgSz_{text}._y - __mgBarMC._y) * {value2};");
				list.Add("      }");
			}
			list.Add("   }");
		}
		if (barPulseLowHp)
		{
			int? lowHpThreshold = t.LowHpThreshold;
			int num3;
			if (lowHpThreshold.HasValue)
			{
				int valueOrDefault = lowHpThreshold.GetValueOrDefault();
				num3 = Math.Clamp(valueOrDefault, 1, 99);
			}
			else
			{
				num3 = 25;
			}
			int value3 = num3;
			list.Add("   var __mgFill = __mgBarMC.healthBar;");
			list.Add("   if(__mgFill != undefined)");
			list.Add("   {");
			list.Add("      __mgFill.__mgOwner = this;");
			list.Add($"      __mgFill.__mgThr = {value3};");
			list.Add("      __mgFill.__mgPh = 0;");
			list.Add("      __mgFill.onEnterFrame = function()");
			list.Add("      {");
			list.Add("         if(this.__mgOwner.currentHealthValue <= this.__mgThr && this.__mgOwner.currentHealthValue > 0)");
			list.Add("         {");
			list.Add("            this.__mgPh = this.__mgPh + 0.3;");
			list.Add("            this._alpha = 55 + 45 * Math.sin(this.__mgPh);");
			list.Add("         }");
			list.Add("         else if(this._alpha != 100)");
			list.Add("         {");
			list.Add("            this._alpha = 100;");
			list.Add("            this.__mgPh = 0;");
			list.Add("         }");
			list.Add("      };");
			list.Add("   }");
		}
		list.Add("}");
		return InsertAfterAnchor(s, "this.HEALTH_ARMOUR_BAR_MC = this.HEALTH_ARMOUR_ABILITY.healthArmourMC;", Block("BarStyle", "      " + string.Join("\n      ", list)), notes, "Стиль полоски");
		static string ColourLines(BarColors c)
		{
			List<string> list2 = new List<string>();
			if (c.Hp != null)
			{
				var (value4, value5, value6) = Hex(c.Hp, (255, 255, 255));
				list2.Add($"this.colourHealth = {{r:{value4},g:{value5},b:{value6}}};");
			}
			if (c.Ar != null)
			{
				var (value7, value8, value9) = Hex(c.Ar, (96, 165, 250));
				list2.Add($"this.colourArmour = {{r:{value7},g:{value8},b:{value9}}};");
			}
			return string.Join("\n      ", list2);
		}
		static BarColors KitNeutral(BarColors c, bool kit)
		{
			if (!kit)
			{
				return c;
			}
			return c with
			{
				Hp = (c.Hp ?? "#FFFFFF"),
				Ar = (c.Ar ?? "#FFFFFF")
			};
		}
	}

	private static string ApplyBarCosmetics(string s, MinimapTweaks t, List<string> notes)
	{
		string text = (t.BarPosition ?? "default").Trim().ToLowerInvariant();
		if ((!BarMoveRequested(t) && t.BarHpColor == null && t.BarArmorColor == null && !(Math.Abs(t.BarScale - 100.0) > 0.01) && !t.BarScaleY.HasValue) || text == "left" || text == "right" || BarSplitRequested(t))
		{
			return s;
		}
		string body = "if(this.mapType == 1 && this.HEALTH_ARMOUR_ABILITY != undefined)\n      {\n         var __mgCosB = this.HEALTH_ARMOUR_ABILITY.healthArmourMC;\n         var __mgCosBg = this.HEALTH_ARMOUR_ABILITY.bar_bg;\n         var __mgCosAir = this.HEALTH_ARMOUR_ABILITY.airMC;\n         if(__mgCosBg != undefined && __mgCosBg._totalframes >= 2 && (__mgCosAir == undefined || __mgCosAir._visible != true))\n         {\n            __mgCosBg.gotoAndStop(2);\n            this.multiplayerScaleModifier = 2.049;\n            if(this.HEALTH_ARMOUR_BAR_MC != undefined && this.HEALTH_ARMOUR_BAR_MC.armourTrough != undefined)\n            {\n               this.HEALTH_ARMOUR_BAR_MC.armourTrough._xscale = 204.9;\n            }\n            if(this.ARMOUR != undefined)\n            {\n               this.ARMOUR._xscale = this.currentArmourValue * 2.049;\n            }\n            if(this.ABILITY_BAR_MC != undefined)\n            {\n               this.ABILITY_BAR_MC._visible = false;\n            }\n         }\n         else if(this.HEALTH_ARMOUR_BAR_MC != undefined)\n         {\n            if(this.HEALTH_ARMOUR_BAR_MC.armourTrough != undefined)\n            {\n               this.HEALTH_ARMOUR_BAR_MC.armourTrough._xscale = 100 * this.multiplayerScaleModifier;\n            }\n            if(this.ARMOUR != undefined)\n            {\n               this.ARMOUR._xscale = this.currentArmourValue * this.multiplayerScaleModifier;\n            }\n         }\n         var __mgCosSh = this.HEALTH_ARMOUR_ABILITY.mgShadowMC;\n         if(__mgCosSh != undefined && __mgCosB != undefined)\n         {\n            var __mgBB = __mgCosB.getBounds(this.HEALTH_ARMOUR_ABILITY);\n            var __mgSB = __mgCosSh.getBounds(this.HEALTH_ARMOUR_ABILITY);\n            if(__mgSB.yMax - __mgSB.yMin > 0.1 && __mgBB.yMax - __mgBB.yMin > 0.1)\n            {\n               __mgCosSh._yscale *= (__mgBB.yMax - __mgBB.yMin + 2) / (__mgSB.yMax - __mgSB.yMin);\n               __mgSB = __mgCosSh.getBounds(this.HEALTH_ARMOUR_ABILITY);\n               __mgCosSh._y += __mgBB.yMin - 1 - __mgSB.yMin;\n            }\n            if(__mgSB.xMax - __mgSB.xMin > 0.1 && __mgBB.xMax - __mgBB.xMin > 0.1)\n            {\n               __mgCosSh._xscale *= (__mgBB.xMax - __mgBB.xMin + 2) / (__mgSB.xMax - __mgSB.xMin);\n               __mgSB = __mgCosSh.getBounds(this.HEALTH_ARMOUR_ABILITY);\n               __mgCosSh._x += __mgBB.xMin - 1 - __mgSB.xMin;\n            }\n         }\n      }";
		return InsertAtFnEnd(s, "function rescaleAllBars(", Block("BarCos", body), notes);
	}

	public static bool BigBarShadowRequested(MinimapTweaks t)
	{
		bool flag;
		switch (t.BarBigPosition)
		{
		case "top":
		case "bottom":
		case "left":
		case "right":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag && !(Math.Abs((t.BarBigScale ?? 100.0) - 100.0) > 0.01) && !(Math.Abs((t.BarBigScaleY ?? 100.0) - 100.0) > 0.01))
		{
			return t.BarBigFrameColor != null;
		}
		return true;
	}

	private static string ApplyBigBarShadowFit(string s, MinimapTweaks t, List<string> notes)
	{
		bool flag = !BigBarShadowRequested(t);
		if (!flag)
		{
			string barBigPosition = t.BarBigPosition;
			bool flag2 = ((barBigPosition == "left" || barBigPosition == "right") ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return s;
		}
		string text = F(0.4115226337448559);
		string text2 = F(0.8230452674897119);
		string body = "if(this.mapType != 1 && this.HEALTH_ARMOUR_ABILITY.mgShadowMC != undefined && this.HEALTH_ARMOUR_ABILITY.healthArmourMC != undefined)\n      {\n         var __mgBgS = this.HEALTH_ARMOUR_ABILITY.mgShadowMC;\n         var __mgBgB = this.HEALTH_ARMOUR_ABILITY.healthArmourMC.getBounds(this.HEALTH_ARMOUR_ABILITY);\n         var __mgBgR = __mgBgS.getBounds(this.HEALTH_ARMOUR_ABILITY);\n         if(__mgBgR.yMax - __mgBgR.yMin > 0.01 && __mgBgB.yMax - __mgBgB.yMin > 0.01)\n         {\n            __mgBgS._yscale *= (__mgBgB.yMax - __mgBgB.yMin + " + text2 + ") / (__mgBgR.yMax - __mgBgR.yMin);\n            __mgBgR = __mgBgS.getBounds(this.HEALTH_ARMOUR_ABILITY);\n            __mgBgS._y += __mgBgB.yMin - " + text + " - __mgBgR.yMin;\n         }\n         if(__mgBgR.xMax - __mgBgR.xMin > 0.01 && __mgBgB.xMax - __mgBgB.xMin > 0.01)\n         {\n            __mgBgS._xscale *= (__mgBgB.xMax - __mgBgB.xMin + " + text2 + ") / (__mgBgR.xMax - __mgBgR.xMin);\n            __mgBgR = __mgBgS.getBounds(this.HEALTH_ARMOUR_ABILITY);\n            __mgBgS._x += __mgBgB.xMin - " + text + " - __mgBgR.xMin;\n         }\n      }";
		return InsertAtFnEnd(s, "function rescaleAllBars(", Block("BarCosBig", body), notes);
	}

	private static string ApplyBarFrameColor(string s, MinimapTweaks t, List<string> notes)
	{
		if (t.BarFrameColor == null && t.BarBigFrameColor == null)
		{
			return s;
		}
		string text = Body(t.BarFrameColor);
		string text2 = Body(t.BarBigFrameColor);
		string text3 = ((text == text2) ? text : ByMapType(text, text2));
		s = InsertAtFnEnd(s, "function SETUP_HEALTH_ARMOUR(", Block("Frame0", "      " + text3), notes);
		s = InsertAtFnEnd(s, "function rescaleAllBars(", Block("Frame1", "      " + text3), notes);
		return s;
		static string Body(string? hex)
		{
			if (hex == null)
			{
				return "";
			}
			(int r, int g, int b) c = Hex(hex, (0, 0, 0));
			return Flat("Fb", "this.HEALTH_ARMOUR_ABILITY.bar_bg") + "\n      " + Flat("Fs", "this.HEALTH_ARMOUR_ABILITY.mgShadowMC");
			string Flat(string id, string mc)
			{
				return "if(" + mc + " != undefined)\n      {\n" + $"         var __mgA{id} = {mc}._alpha;\n" + $"         var __mgC{id} = new Color({mc});\n" + $"         __mgC{id}.setTransform({{ra:0,rb:{c.r},ga:0,gb:{c.g},ba:0,bb:{c.b},aa:__mgA{id},ab:0}});\n" + "      }";
			}
		}
	}

	private static string ApplyBarFlatColor(string s, MinimapTweaks t, List<string> notes)
	{
		(string Hp, string Ar, bool WantHp, bool WantAr) tuple = FlatBodies(t, SmallBarColors(t));
		string item = tuple.Hp;
		string item2 = tuple.Ar;
		bool item3 = tuple.WantHp;
		bool item4 = tuple.WantAr;
		bool flag = BigBarDiffers(t);
		string big;
		string big2;
		bool flag2;
		bool flag3;
		if (flag)
		{
			(big, big2, flag2, flag3) = FlatBodies(t, BigBarColors(t));
		}
		else
		{
			string text = item2;
			bool flag4 = item3;
			bool flag5 = item4;
			flag3 = flag5;
			flag2 = flag4;
			big2 = text;
			big = item;
		}
		bool flag6 = item3 || (flag & flag2);
		bool flag7 = item4 || (flag & flag3);
		if (!flag6 && !flag7)
		{
			return s;
		}
		string text2 = (flag ? ByMapType(item, big) : item);
		string text3 = (flag ? ByMapType(item2, big2) : item2);
		if (flag6)
		{
			s = InsertAtFnEnd(s, "function SETUP_HEALTH_ARMOUR(", Block("FlatH0", "      " + text2), notes);
			s = InsertAtFnEnd(s, "function SET_PLAYER_HEALTH(", Block("FlatH1", "      " + text2), notes);
			s = InsertAtFnEnd(s, "function flashHealthBarRed(", Block("FlatH2", "      " + text2), notes);
			s = InsertAtFnEnd(s, "function removeRedHealthBar(", Block("FlatH3", "      " + text2), notes);
			s = InsertAtFnEnd(s, "function rescaleAllBars(", Block("FlatH4", "      " + text2), notes);
		}
		if (flag7)
		{
			s = InsertAtFnEnd(s, "function SETUP_HEALTH_ARMOUR(", Block("FlatA0", "      " + text3), notes);
			s = InsertAtFnEnd(s, "function SET_PLAYER_ARMOUR(", Block("FlatA1", "      " + text3), notes);
			s = InsertAtFnEnd(s, "function rescaleAllBars(", Block("FlatA2", "      " + text3), notes);
		}
		return s;
	}

	private static (string Hp, string Ar, bool WantHp, bool WantAr) FlatBodies(MinimapTweaks t, BarColors c)
	{
		bool flag = c.Hp != null && !t.BarHpGradient;
		bool flag2 = c.Ar != null;
		bool flag3 = flag || c.HpTr != null;
		bool flag4 = flag2 || c.ArTr != null;
		string item = "";
		if (flag3)
		{
			(int, int, int) c2 = Hex(c.Hp, (255, 255, 255));
			(int, int, int) tuple = ((c.HpTr != null) ? Hex(c.HpTr, Dim(c2)) : Dim(c2));
			string text = (flag ? (Flat("Hf", "this.HEALTH", c2) + "\n      ") : "") + Flat("Ht", "this.HEALTH_ARMOUR_BAR_MC.healthTrough", tuple);
			if ((t.LowHpColor != null) & flag)
			{
				(int, int, int) c3 = Hex(t.LowHpColor, (194, 80, 80));
				(int, int, int) c4 = ((c.HpTr != null) ? tuple : Dim(c3));
				string text2 = Flat("Lf", "this.HEALTH", c3) + "\n      " + Flat("Lt", "this.HEALTH_ARMOUR_BAR_MC.healthTrough", c4);
				item = "if(this.healthLow == true)\n      {\n      " + text2 + "\n      }\n      else\n      {\n      " + text + "\n      }";
			}
			else
			{
				item = text;
			}
		}
		string item2 = "";
		if (flag4)
		{
			(int, int, int) c5 = Hex(c.Ar, (96, 165, 250));
			(int, int, int) c6 = ((c.ArTr != null) ? Hex(c.ArTr, Dim(c5)) : Dim(c5));
			item2 = (flag2 ? (Flat("Af", "this.ARMOUR", c5) + "\n      ") : "") + Flat("At", "this.HEALTH_ARMOUR_BAR_MC.armourTrough", c6);
		}
		return (Hp: item, Ar: item2, WantHp: flag3, WantAr: flag4);
		static (int r, int g, int b) Dim((int r, int g, int b) tuple2)
		{
			return (r: (int)Math.Round((double)tuple2.r * 0.22), g: (int)Math.Round((double)tuple2.g * 0.22), b: (int)Math.Round((double)tuple2.b * 0.22));
		}
		static string Flat(string id, string mc, (int r, int g, int b) tuple2)
		{
			return "if(" + mc + " != undefined)\n      {\n" + $"         var __mgA{id} = {mc}._alpha;\n" + $"         var __mgC{id} = new Color({mc});\n" + $"         __mgC{id}.setTransform({{ra:0,rb:{tuple2.r},ga:0,gb:{tuple2.g},ba:0,bb:{tuple2.b},aa:__mgA{id},ab:0}});\n" + "      }";
		}
	}

	private static string ApplyBarGradient(string s, MinimapTweaks t, List<string> notes)
	{
		if (!t.BarHpGradient)
		{
			return s;
		}
		(int r, int g, int b) tuple = Hex(t.BarGradFullColor ?? t.BarHpColor, (52, 211, 153));
		int item = tuple.r;
		int item2 = tuple.g;
		int item3 = tuple.b;
		(int r, int g, int b) tuple2 = Hex(t.BarGradLowColor ?? t.LowHpColor, (255, 59, 59));
		int item4 = tuple2.r;
		int item5 = tuple2.g;
		int item6 = tuple2.b;
		(int r, int g, int b) tuple3 = Hex(t.BarGradMidColor, (255, 212, 0));
		int item7 = tuple3.r;
		int item8 = tuple3.g;
		int item9 = tuple3.b;
		string text = "if(this.HEALTH != undefined)\n      {\n         var __mgGp = newHealthValue;\n         if(__mgGp < 0){ __mgGp = 0; }\n         if(__mgGp > 100){ __mgGp = 100; }\n         var __mgGr; var __mgGg; var __mgGb; var __mgGt;\n         if(__mgGp >= 50)\n         {\n            __mgGt = (__mgGp - 50) / 50;\n" + $"            __mgGr = Math.round({item7} + ({item} - {item7}) * __mgGt);\n" + $"            __mgGg = Math.round({item8} + ({item2} - {item8}) * __mgGt);\n" + $"            __mgGb = Math.round({item9} + ({item3} - {item9}) * __mgGt);\n" + "         }\n         else\n         {\n            __mgGt = __mgGp / 50;\n" + $"            __mgGr = Math.round({item4} + ({item7} - {item4}) * __mgGt);\n" + $"            __mgGg = Math.round({item5} + ({item8} - {item5}) * __mgGt);\n" + $"            __mgGb = Math.round({item6} + ({item9} - {item6}) * __mgGt);\n" + "         }\n         com.rockstargames.ui.utils.Colour.Colourise(this.HEALTH,__mgGr,__mgGg,__mgGb,100);\n      }";
		return InsertAtFnEnd(s, "function SET_PLAYER_HEALTH(", Block("BarGrad", "      " + text), notes);
	}

	internal static (double Sx, double Sy)? SmallBarGroupScale(MinimapTweaks t)
	{
		double num = Math.Clamp(t.BarScale, 30.0, 200.0);
		double num2 = Math.Clamp(t.BarScaleY ?? t.BarScale, 30.0, 200.0);
		if ((!(Math.Abs(num - 100.0) > 0.01) && !(Math.Abs(num2 - 100.0) > 0.01) && !t.BarScaleY.HasValue) || BarSplitRequested(t))
		{
			return null;
		}
		return (num / 100.0, num2 / 100.0);
	}

	internal static double BigBarGroupStretch(MinimapTweaks t, double fileSx)
	{
		double num = Math.Clamp(t.BarBigScale ?? 100.0, 30.0, 200.0) / 100.0;
		double num2 = Math.Clamp(t.BarBigScaleY ?? 100.0, 30.0, 200.0) / 100.0;
		string barBigPosition = t.BarBigPosition;
		if ((barBigPosition == "left" || barBigPosition == "right") ? true : false)
		{
			if (!(fileSx > 1E-06))
			{
				return 1.0;
			}
			return fileSx * 179.0 * num2 / (123.0 * num);
		}
		return num2 / num;
	}

	public static bool BarMoveRequested(MinimapTweaks t)
	{
		if (!((t.BarPosition ?? "default").Trim().ToLowerInvariant() != "default") && !BarSplitRequested(t) && !(Math.Abs(Math.Clamp(t.BarOffsetX, -200.0, 200.0)) > 0.01))
		{
			return Math.Abs(Math.Clamp(t.BarOffsetY, -200.0, 200.0)) > 0.01;
		}
		return true;
	}

	private static string ApplyBarPosition(string s, MinimapTweaks t, List<string> notes)
	{
		string text = (t.BarPosition ?? "default").Trim().ToLowerInvariant();
		double num = Math.Clamp(t.BarOffsetX, -200.0, 200.0);
		double num2 = Math.Clamp(t.BarOffsetY, -200.0, 200.0);
		bool flag = Math.Abs(num) > 0.01 || Math.Abs(num2) > 0.01;
		bool flag2;
		switch (t.BarBigPosition)
		{
		case "top":
		case "bottom":
		case "left":
		case "right":
			flag2 = true;
			break;
		default:
			flag2 = false;
			break;
		}
		string text2 = (flag2 ? t.BarBigPosition : null);
		double num3 = Math.Clamp(t.BarBigScale ?? 100.0, 30.0, 200.0) / 100.0;
		double num4 = Math.Clamp(t.BarBigScaleY ?? 100.0, 30.0, 200.0) / 100.0;
		bool flag3 = Math.Abs(num3 - 1.0) > 0.001 || Math.Abs(num4 - 1.0) > 0.001;
		if (text == "default" && !flag && text2 == null && !flag3)
		{
			return s;
		}
		List<string> list = new List<string> { "var __mgBar = this.HEALTH_ARMOUR_BAR_MC;", "var __mgBg = this.HEALTH_ARMOUR_ABILITY.bar_bg;", "var __mgAbil = this.HEALTH_ARMOUR_ABILITY.abilityMC;", "var __mgAir = this.HEALTH_ARMOUR_ABILITY.airMC;", "var __mgSh = this.HEALTH_ARMOUR_ABILITY.mgShadowMC;", "var __mgBar0y = __mgBar._y;", "if(this.mapType == 1)", "{" };
		switch (text)
		{
		case "top":
		case "bottom":
		{
			list.Add("   var __mgDy = " + F(((text == "top") ? 3.5 : 126.0) + num2) + " - __mgBar0y;");
			string[] array = new string[4] { "__mgBar", "__mgBg", "__mgAbil", "__mgAir" };
			foreach (string text3 in array)
			{
				list.Add("   " + text3 + "._y += __mgDy;");
				if (Math.Abs(num) > 0.01)
				{
					list.Add($"   {text3}._x += {F(num)};");
				}
			}
			list.Add("   if(__mgSh != undefined)");
			list.Add("   {");
			list.Add("      __mgSh._y += __mgDy;");
			if (Math.Abs(num) > 0.01)
			{
				list.Add("      __mgSh._x += " + F(num) + ";");
			}
			list.Add("   }");
			break;
		}
		case "left":
		case "right":
		{
			double num5 = 6.0 * Math.Clamp(t.BarScaleY ?? t.BarScale, 30.0, 200.0) / 100.0;
			list.Add("   __mgBar._rotation = 90;");
			list.Add("   __mgBar._x = " + F(((text == "left") ? 10.0 : (181.0 + num5)) + num) + ";");
			list.Add("   __mgBar._y = " + F(8.0 + num2) + ";");
			list.Add("   __mgBg._visible = false;");
			list.Add("   __mgAbil._visible = false;");
			list.Add("   __mgAir._visible = false;");
			list.Add("   if(__mgSh != undefined)");
			list.Add("   {");
			list.Add("      __mgSh._visible = false;");
			list.Add("   }");
			break;
		}
		default:
		{
			string[] array = new string[4] { "__mgBar", "__mgBg", "__mgAbil", "__mgAir" };
			foreach (string value in array)
			{
				list.Add($"   {value}._x += {F(num)};");
				list.Add($"   {value}._y += {F(num2)};");
			}
			list.Add("   if(__mgSh != undefined)");
			list.Add("   {");
			list.Add("      __mgSh._x += " + F(num) + ";");
			list.Add("      __mgSh._y += " + F(num2) + ";");
			list.Add("   }");
			break;
		}
		}
		list.Add("}");
		if ((text2 != null) | flag3)
		{
			list.Add("else");
			list.Add("{");
			if ((text2 == "left" || text2 == "right") ? true : false)
			{
				if (Math.Abs(num4 - 1.0) > 0.001)
				{
					list.Add("   if(__mgBar.__mgOy0 == undefined) { __mgBar.__mgOy0 = __mgBar._yscale; }");
					list.Add("   __mgBar._yscale = __mgBar.__mgOy0 * " + F(num4) + ";");
				}
				list.Add("   var __mgTh = 6 * __mgBar._yscale / 100;");
				list.Add((Math.Abs(num3 - 1.0) > 0.001) ? ("   __mgBar._xscale = 12300 / 179 * " + F(num3) + ";") : "   __mgBar._xscale = 12300 / 179;");
				list.Add("   __mgBar._rotation = 90;");
				list.Add((text2 == "left") ? "   __mgBar._x = 36.25 + __mgTh;" : "   __mgBar._x = 153.25;");
				list.Add("   __mgBar._y = " + F(6.5 + 123.0 * (1.0 - num3) / 2.0) + ";");
				string[] array = new string[4] { "__mgBg", "__mgAbil", "__mgAir", "__mgSh" };
				foreach (string value2 in array)
				{
					list.Add($"   if({value2} != undefined) {{ {value2}._visible = false; }}");
				}
				list.Add("}");
			}
			else if (flag3)
			{
				list.Add("   var __mgList = [__mgBar, __mgBg, __mgAbil, __mgAir, __mgSh];");
				list.Add("   for(var __mgI = 0; __mgI < 5; __mgI++)");
				list.Add("   {");
				list.Add("      var __mgC = __mgList[__mgI];");
				list.Add("      if(__mgC != undefined && __mgC.__mgO == undefined) { __mgC.__mgO = {x:__mgC._x, y:__mgC._y, sx:__mgC._xscale, sy:__mgC._yscale}; }");
				list.Add("   }");
				list.Add("   var __mgO = __mgBar.__mgO;");
				list.Add("   var __mgYp = __mgO.y;");
				if (text2 == "bottom")
				{
					list.Add("   if(__mgO.y <= 60) { __mgYp = __mgO.y + 125.5; }");
				}
				if (text2 == "top")
				{
					list.Add("   if(__mgO.y > 60) { __mgYp = __mgO.y - 121.75; }");
				}
				list.Add("   var __mgL0 = 179 * __mgO.sx / 100;");
				list.Add("   var __mgT0 = 6 * __mgO.sy / 100;");
				list.Add("   var __mgNx = __mgO.x + __mgL0 * " + F(1.0 - num3) + " / 2;");
				list.Add("   var __mgNy = __mgYp <= 60 ? __mgYp + __mgT0 * " + F(1.0 - num4) + " : __mgYp;");
				list.Add("   for(var __mgJ = 0; __mgJ < 5; __mgJ++)");
				list.Add("   {");
				list.Add("      var __mgD = __mgList[__mgJ];");
				list.Add("      if(__mgD != undefined)");
				list.Add("      {");
				list.Add("         __mgD._xscale = __mgD.__mgO.sx * " + F(num3) + ";");
				list.Add("         __mgD._yscale = __mgD.__mgO.sy * " + F(num4) + ";");
				list.Add("         __mgD._x = __mgNx + (__mgD.__mgO.x - __mgO.x) * " + F(num3) + ";");
				list.Add("         __mgD._y = __mgNy + (__mgD.__mgO.y - __mgO.y) * " + F(num4) + ";");
				list.Add("      }");
				list.Add("   }");
				list.Add("}");
			}
			else
			{
				list.Add("   var __mgBigLow = __mgBar._y > 60;");
				list.Add("   var __mgBdy = 0;");
				list.Add((text2 == "bottom") ? "   if(!__mgBigLow) { __mgBdy = 125.5; }" : "   if(__mgBigLow) { __mgBdy = -121.75; }");
				list.Add("   if(__mgBdy != 0)");
				list.Add("   {");
				list.Add("      __mgBar._y += __mgBdy;");
				string[] array = new string[4] { "__mgBg", "__mgAbil", "__mgAir", "__mgSh" };
				foreach (string value3 in array)
				{
					list.Add($"      if({value3} != undefined) {{ {value3}._y += __mgBdy; }}");
				}
				list.Add("   }");
				list.Add("}");
			}
		}
		return InsertAfterAnchor(s, "this.HEALTH_ARMOUR_BAR_MC = this.HEALTH_ARMOUR_ABILITY.healthArmourMC;", Block("Bar", "      " + string.Join("\n      ", list)), notes, "Позиция хелсбара");
	}

	public static bool BarSplitRequested(MinimapTweaks? t)
	{
		if ((object)t != null && t.BarLayout != null && Array.IndexOf(SplitLayouts, t.BarLayout) >= 0)
		{
			double? barHpCx = t.BarHpCx;
			if (barHpCx.HasValue)
			{
				double valueOrDefault = barHpCx.GetValueOrDefault();
				if (double.IsFinite(valueOrDefault))
				{
					barHpCx = t.BarHpCy;
					if (barHpCx.HasValue)
					{
						double valueOrDefault2 = barHpCx.GetValueOrDefault();
						if (double.IsFinite(valueOrDefault2))
						{
							barHpCx = t.BarHpLen;
							if (barHpCx.HasValue)
							{
								double valueOrDefault3 = barHpCx.GetValueOrDefault();
								if (valueOrDefault3 > 0.5)
								{
									barHpCx = t.BarArCx;
									if (barHpCx.HasValue)
									{
										double valueOrDefault4 = barHpCx.GetValueOrDefault();
										if (double.IsFinite(valueOrDefault4))
										{
											barHpCx = t.BarArCy;
											if (barHpCx.HasValue)
											{
												double valueOrDefault5 = barHpCx.GetValueOrDefault();
												if (double.IsFinite(valueOrDefault5))
												{
													barHpCx = t.BarArLen;
													if (barHpCx.HasValue)
													{
														double valueOrDefault6 = barHpCx.GetValueOrDefault();
														return valueOrDefault6 > 0.5;
													}
												}
											}
										}
									}
								}
							}
						}
					}
				}
			}
		}
		return false;
	}

	private static (double X, double Y, double Cos, double Sin) BarStart(double cx, double cy, double len, double th, double rot)
	{
		double num = rot * Math.PI / 180.0;
		double num2 = Math.Cos(num);
		double num3 = Math.Sin(num);
		if (Math.Abs(num2) < 1E-09)
		{
			num2 = 0.0;
		}
		if (Math.Abs(num3) < 1E-09)
		{
			num3 = 0.0;
		}
		return (X: cx - (num2 * len / 2.0 - num3 * th / 2.0), Y: cy - (num3 * len / 2.0 + num2 * th / 2.0), Cos: num2, Sin: num3);
	}

	public static SplitBarPlace? SplitPlace(MinimapTweaks? t, bool hp)
	{
		if (!BarSplitRequested(t))
		{
			return null;
		}
		double th = 6.0 * Math.Clamp(t.BarScaleY ?? t.BarScale, 30.0, 200.0) / 100.0;
		double len = Math.Clamp((hp ? t.BarHpLen : t.BarArLen).Value, 2.0, 240.0);
		double rot = NormDeg((hp ? t.BarHpRot : t.BarArRot).GetValueOrDefault());
		(double, double, double, double) tuple = BarStart(Math.Clamp((hp ? t.BarHpCx : t.BarArCx).Value, -40.0, 240.0), Math.Clamp((hp ? t.BarHpCy : t.BarArCy).Value, -40.0, 180.0), len, th, rot);
		return new SplitBarPlace(tuple.Item1, tuple.Item2, tuple.Item3, tuple.Item4, rot, len, th);
	}

	public static SplitBarPlace? SplitAbilityPlace(MinimapTweaks? t)
	{
		if (!BarSplitRequested(t) || t.BarAbHide == true)
		{
			return null;
		}
		double num = 6.0 * Math.Clamp(t.BarScaleY ?? t.BarScale, 30.0, 200.0) / 100.0;
		double? barAbCx = t.BarAbCx;
		double num2;
		double value2;
		double value3;
		double value;
		if (barAbCx.HasValue)
		{
			double valueOrDefault = barAbCx.GetValueOrDefault();
			if (double.IsFinite(valueOrDefault))
			{
				barAbCx = t.BarAbCy;
				if (barAbCx.HasValue)
				{
					double valueOrDefault2 = barAbCx.GetValueOrDefault();
					if (double.IsFinite(valueOrDefault2))
					{
						barAbCx = t.BarAbLen;
						if (barAbCx.HasValue)
						{
							double valueOrDefault3 = barAbCx.GetValueOrDefault();
							if (valueOrDefault3 > 0.5)
							{
								num2 = NormDeg(t.BarAbRot.GetValueOrDefault());
								value = valueOrDefault3;
								value2 = valueOrDefault2;
								value3 = valueOrDefault;
								goto IL_01df;
							}
						}
					}
				}
			}
		}
		num2 = NormDeg(t.BarArRot.GetValueOrDefault());
		value = t.BarArLen.Value;
		double num3 = num2 * Math.PI / 180.0;
		double num4 = 0.0 - Math.Sin(num3);
		double num5 = Math.Cos(num3);
		double num6 = (((95.5 - t.BarArCx.Value) * num4 + (65.0 - t.BarArCy.Value) * num5 >= 0.0) ? 1 : (-1));
		value3 = t.BarArCx.Value + num6 * num4 * (num + 1.5);
		value2 = t.BarArCy.Value + num6 * num5 * (num + 1.5);
		goto IL_01df;
		IL_01df:
		value = Math.Clamp(value, 2.0, 240.0);
		(double, double, double, double) tuple = BarStart(Math.Clamp(value3, -40.0, 240.0), Math.Clamp(value2, -40.0, 180.0), value, num, num2);
		return new SplitBarPlace(tuple.Item1, tuple.Item2, tuple.Item3, tuple.Item4, num2, value, num);
	}

	private static string ApplyBarSplit(string s, MinimapTweaks t, List<string> notes)
	{
		SplitBarPlace? splitBarPlace = SplitPlace(t, hp: true);
		double th;
		if (splitBarPlace.HasValue)
		{
			SplitBarPlace valueOrDefault = splitBarPlace.GetValueOrDefault();
			splitBarPlace = SplitPlace(t, hp: false);
			if (splitBarPlace.HasValue)
			{
				SplitBarPlace valueOrDefault2 = splitBarPlace.GetValueOrDefault();
				th = valueOrDefault.Th;
				SplitBarPlace? splitBarPlace2 = SplitAbilityPlace(t);
				string text = "if(this.HEALTH_ARMOUR_ABILITY.bar_bg != undefined) { this.HEALTH_ARMOUR_ABILITY.bar_bg._visible = false; }\n" + ((!splitBarPlace2.HasValue) ? "         if(this.HEALTH_ARMOUR_ABILITY.abilityMC != undefined) { this.HEALTH_ARMOUR_ABILITY.abilityMC._visible = false; this.HEALTH_ARMOUR_ABILITY.abilityMC._x = -10000; }\n         if(this.HEALTH_ARMOUR_ABILITY.airMC != undefined) { this.HEALTH_ARMOUR_ABILITY.airMC._visible = false; this.HEALTH_ARMOUR_ABILITY.airMC._x = -10000; }\n" : "") + "         if(this.HEALTH_ARMOUR_ABILITY.mgShadowMC != undefined) { this.HEALTH_ARMOUR_ABILITY.mgShadowMC._visible = false; }";
				string text2;
				if (splitBarPlace2.HasValue)
				{
					SplitBarPlace valueOrDefault3 = splitBarPlace2.GetValueOrDefault();
					text2 = "\n      " + FitClip("abilityMC", "abilityTrough", valueOrDefault3) + "\n      " + FitClip("airMC", "airTrough", valueOrDefault3);
				}
				else
				{
					text2 = "";
				}
				string text3 = text2;
				string text4 = "if(this.mapType == 1 && this.HEALTH_ARMOUR_BAR_MC != undefined)\n      {\n      var __mgSg = this.HEALTH_ARMOUR_BAR_MC;\n      __mgSg._rotation = 0;\n      __mgSg._xscale = 100;\n      __mgSg._yscale = 100;\n      __mgSg._x = 0;\n      __mgSg._y = 0;\n      __mgSg.__mgSplit = true;\n      for(var __mgSk in __mgSg)\n      {\n         if(typeof __mgSg[__mgSk] == \"movieclip\" && __mgSk != \"healthTrough\" && __mgSk != \"healthBarRed\" && __mgSk != \"healthBar\" && __mgSk != \"armourTrough\" && __mgSk != \"armourBar\" && __mgSk != \"mgHpFill\" && __mgSk != \"mgArFill\")\n         {\n            __mgSg[__mgSk]._visible = false;\n         }\n      }\n      " + Fit("healthTrough", valueOrDefault, "100") + "\n      " + Fit("healthBarRed", valueOrDefault, "(this.currentHealthValue > 0 ? this.currentHealthValue : 1)") + "\n      " + Fit("healthBar", valueOrDefault, "(this.currentHealthValue > 0 ? this.currentHealthValue : 1)") + "\n      " + Fit("armourTrough", valueOrDefault2, "100") + "\n      " + Fit("armourBar", valueOrDefault2, "(this.currentArmourValue > 0 ? this.currentArmourValue : 1)") + text3 + "\n         " + text + "\n      }";
				s = InsertAtFnEnd(s, "function SETUP_HEALTH_ARMOUR(", Block("Split0", "      " + text4), notes);
				string text5 = "if(this.mapType == 1 && this.HEALTH.__mgK != undefined && newHealthValue > 0 && newHealthValue < 101)\n      {\n         this.HEALTH._xscale = newHealthValue * this.HEALTH.__mgK;\n         var __mgSr = this.HEALTH_ARMOUR_BAR_MC.healthBarRed;\n         if(__mgSr.__mgK != undefined)\n         {\n            __mgSr._xscale = __mgSr._xscale * __mgSr.__mgK;\n         }\n      }";
				s = InsertAtFnEnd(s, "function SET_PLAYER_HEALTH(", Block("Split1", "      " + text5), notes);
				string text6 = "if(this.mapType == 1 && this.ARMOUR.__mgK != undefined && newArmourValue > 0 && newArmourValue < 101)\n      {\n         this.ARMOUR._xscale = newArmourValue * this.ARMOUR.__mgK;\n      }";
				s = InsertAtFnEnd(s, "function SET_PLAYER_ARMOUR(", Block("Split2", "      " + text6), notes);
				string text7 = "if(this.mapType == 1 && this.HEALTH_ARMOUR_BAR_MC.__mgSplit == true)\n      {\n         if(this.ARMOUR.__mgK != undefined && this.currentArmourValue > 0)\n         {\n            this.ARMOUR._xscale = this.currentArmourValue * this.ARMOUR.__mgK;\n         }\n         var __mgSa = this.HEALTH_ARMOUR_BAR_MC.armourTrough;\n         if(__mgSa.__mgK != undefined)\n         {\n            __mgSa._xscale = 100 * __mgSa.__mgK;\n         }\n         " + text + "\n      }";
				s = InsertAtFnEnd(s, "function rescaleAllBars(", Block("Split3", "      " + text7), notes);
				string text8 = "if(this.mapType == 1 && this.HEALTH_ARMOUR_BAR_MC.__mgSplit == true)\n      {\n         " + text + "\n      }";
				string[] array = new string[3] { "function SET_AIR_BAR(", "function SET_ABILITY_BAR(", "function SET_ABILITY_BAR_VISIBLE(" };
				foreach (string text9 in array)
				{
					if (s.Contains(text9, StringComparison.Ordinal))
					{
						s = InsertAtFnEnd(s, text9, Block("Split4", "      " + text8), notes);
					}
				}
				return s;
			}
		}
		return s;
		string Fit(string part, SplitBarPlace p, string full)
		{
			return "var __mgSc = __mgSg." + part + ";\n      if(__mgSc != undefined)\n      {\n         var __mgSb = __mgSc.getBounds(__mgSc);\n         var __mgSw = __mgSb.xMax - __mgSb.xMin;\n         var __mgSh = __mgSb.yMax - __mgSb.yMin;\n         if(__mgSw > 0.01 && __mgSh > 0.01)\n         {\n            __mgSc.__mgK = " + F(p.Len) + " / __mgSw;\n            var __mgSy = " + F(th) + " / __mgSh;\n            __mgSc._rotation = " + F(p.Rot) + ";\n            __mgSc._yscale = __mgSy * 100;\n            __mgSc._xscale = __mgSc.__mgK * " + full + ";\n" + $"            __mgSc._x = {F(p.X)} - ({F(p.Cos)} * __mgSb.xMin * __mgSc.__mgK - {F(p.Sin)} * __mgSb.yMin * __mgSy);\n" + $"            __mgSc._y = {F(p.Y)} - ({F(p.Sin)} * __mgSb.xMin * __mgSc.__mgK + {F(p.Cos)} * __mgSb.yMin * __mgSy);\n" + "         }\n      }";
		}
		string FitClip(string clip, string trough, SplitBarPlace p)
		{
			return $"var __mgSc = this.HEALTH_ARMOUR_ABILITY.{clip};\n      if(__mgSc != undefined && __mgSc.{trough} != undefined)\n" + "      {\n         var __mgSb = __mgSc." + trough + ".getBounds(__mgSc);\n         var __mgSw = __mgSb.xMax - __mgSb.xMin;\n         var __mgSh = __mgSb.yMax - __mgSb.yMin;\n         if(__mgSw > 0.01 && __mgSh > 0.01)\n         {\n            var __mgSx = " + F(p.Len) + " / __mgSw;\n            var __mgSy = " + F(th) + " / __mgSh;\n            __mgSc._rotation = " + F(p.Rot) + ";\n            __mgSc._xscale = __mgSx * 100;\n            __mgSc._yscale = __mgSy * 100;\n" + $"            __mgSc._x = {F(p.X)} - ({F(p.Cos)} * __mgSb.xMin * __mgSx - {F(p.Sin)} * __mgSb.yMin * __mgSy);\n" + $"            __mgSc._y = {F(p.Y)} - ({F(p.Sin)} * __mgSb.xMin * __mgSx + {F(p.Cos)} * __mgSb.yMin * __mgSy);\n" + "         }\n      }";
		}
	}

	private static string ApplyBarFx(string s, MinimapTweaks t, List<string> notes)
	{
		MinimapBarFxSpec minimapBarFxSpec = MinimapBarFxService.HpSpec(t);
		MinimapBarFxSpec minimapBarFxSpec2 = MinimapBarFxService.ArSpec(t);
		if ((object)minimapBarFxSpec == null && (object)minimapBarFxSpec2 == null)
		{
			return s;
		}
		return ApplyBarFxFixed(s, minimapBarFxSpec, minimapBarFxSpec2, t.BarFxHit == true, notes);
	}

	private static string ApplyBarFxFixed(string s, MinimapBarFxSpec? hp, MinimapBarFxSpec? ar, bool hit, List<string> notes)
	{
		int n = 0;
		if ((object)hp != null)
		{
			Mirror("HEALTH", "mgHpFill");
		}
		if ((object)ar != null)
		{
			Mirror("ARMOUR", "mgArFill");
		}
		if (n == 0)
		{
			notes.Add("[Минимапа] Анимация полос: не нашлось, где игра прячет полосу - видимость не повторяется.");
		}
		if ((object)hp != null)
		{
			string text = "this.HEALTH_ARMOUR_BAR_MC.mgHpFill";
			string text2 = "var __mgLf = " + text + ";\n      if(__mgLf != undefined)\n      {\n         var __mgLw = this.healthLow == true || this.flashHealthActive == true;\n         if(__mgLw != (__mgLf.__low == true))\n         {\n            __mgLf.__low = __mgLw;\n            var __mgLc = new Color(__mgLf);\n            if(__mgLw && this.colourRed != undefined)\n            {\n               __mgLc.setTransform({ra:this.colourRed.r / 2.55,ga:this.colourRed.g / 2.55,ba:this.colourRed.b / 2.55,aa:100,rb:0,gb:0,bb:0,ab:0});\n            }\n            else\n            {\n               __mgLc.setTransform({ra:100,ga:100,ba:100,aa:100,rb:0,gb:0,bb:0,ab:0});\n            }\n         }\n      }";
			s = InsertAtFnEnd(s, "function SET_PLAYER_HEALTH(", Block("FxLow", "      " + text2), notes);
			s = InsertAtFnEnd(s, "function FLASH_HEALTH_BAR(", Block("FxLowF", "      " + text2), notes);
		}
		string value = F(1.0);
		string value2 = 30.ToString(CultureInfo.InvariantCulture);
		string text3 = "mgHit";
		string text4 = "function()\n      {\n         var __o = this.__o;\n         var __hv = this.__hp == true ? __o.currentHealthValue : __o.currentArmourValue;\n         if(this." + text3 + " != undefined)\n         {\n            if(this.__hv != undefined && __hv < this.__hv - 0.5)\n            {\n               this.__fa = 85;\n            }\n            if(this.__fa > 0)\n            {\n               this.__fa = this.__fa - 9;\n               this." + text3 + "._alpha = this.__fa > 0 ? this.__fa : 0;\n            }\n         }\n         this.__hv = __hv;\n         if(this.__rt == true && this.l0 != undefined)\n         {\n            var __h = __hv;\n            if(__h == undefined || __h < 0)\n            {\n               __h = 0;\n            }\n            if(__h > 100)\n            {\n               __h = 100;\n            }\n            var __hz = (this.__rt0 + (this.__rt1 - this.__rt0) * (1 - __h / 100)) * this.__sp;\n" + $"            this.__ph = (this.__ph + __hz * {value}) % {value2};\n" + "            this.l0.gotoAndStop(1 + Math.floor(this.__ph));\n         }\n      }";
		string text5 = Bind("mgHpFill", isHp: true, hp);
		string text6 = Bind("mgArFill", isHp: false, ar);
		if (text5.Length == 0 && text6.Length == 0)
		{
			return s;
		}
		string text7 = "if(this.HEALTH_ARMOUR_BAR_MC != undefined)\n      {\n      var __mgFxFn = " + text4 + ";\n      " + text5 + "\n      " + text6 + "\n      }";
		return InsertAtFnEnd(s, "function SETUP_HEALTH_ARMOUR(", Block("BarFxHit", "      " + text7), notes);
		string Bind(string fill, bool isHp, MinimapBarFxSpec? sp)
		{
			if ((object)sp == null)
			{
				return "";
			}
			(double, double)? tuple = MinimapBarFxService.RateOf(sp.Style);
			if (!hit && !tuple.HasValue)
			{
				return "";
			}
			string text8;
			if (tuple.HasValue)
			{
				(double, double) valueOrDefault = tuple.GetValueOrDefault();
				text8 = $"         __mgF.__rt = true;\n         __mgF.__rt0 = {F(valueOrDefault.Item1)};\n         __mgF.__rt1 = {F(valueOrDefault.Item2)};\n         __mgF.__sp = {F(Math.Clamp(sp.Speed, 0.25, 3.0))};\n         __mgF.__ph = 0;\n         __mgF.l0.stop();\n";
			}
			else
			{
				text8 = "         __mgF.__rt = false;\n";
			}
			string text9 = text8;
			return "var __mgF = this.HEALTH_ARMOUR_BAR_MC." + fill + ";\n      if(__mgF != undefined)\n      {\n         __mgF.__o = this;\n         __mgF.__hp = " + (isHp ? "true" : "false") + ";\n         __mgF.__hv = undefined;\n         __mgF.__fa = 0;\n" + text9 + "         __mgF.onEnterFrame = __mgFxFn;\n      }";
		}
		void Mirror(string member, string fill)
		{
			s = Regex.Replace(s, "(this\\." + member + "\\._visible = (true|false);)", (Match m) =>
			{
				int num = n;
				n = num + 1;
				return m.Groups[1].Value + "\n      " + Block("FxVis" + n, $"      if({"this.HEALTH_ARMOUR_BAR_MC."}{fill} != undefined)\n      {{\n         {"this.HEALTH_ARMOUR_BAR_MC."}{fill}._visible = {m.Groups[2].Value};\n      }}");
			});
		}
	}

	private static string ApplyBorderFx(string s, MinimapTweaks t, List<string> notes)
	{
		if (!MinimapBorderService.ReactiveRequested(t))
		{
			return s;
		}
		string text = "mgLow";
		string text2 = "mgHit";
		string text3 = "mgWant";
		string text4 = "var __mgBd = this.HEALTH_ARMOUR_ABILITY.mgBorderMC;\n      if(__mgBd != undefined)\n      {\n         __mgBd.__o = this;\n         __mgBd.__l = undefined;\n         __mgBd.__w = undefined;\n         __mgBd.__hv = undefined;\n         __mgBd.__fa = 0;\n         __mgBd.onEnterFrame = function()\n         {\n            var __o = this.__o;\n            if(this." + text + " != undefined)\n            {\n               var __l = __o.healthLow == true && __o.currentHealthValue > 0;\n               if(__l != this.__l)\n               {\n                  this.__l = __l;\n                  this." + text + "._alpha = __l ? 100 : 0;\n               }\n            }\n            if(this." + text3 + " != undefined)\n            {\n               var __w = __o.wantedOverlayActive == true;\n               if(__w != this.__w)\n               {\n                  this.__w = __w;\n                  this." + text3 + "._alpha = __w ? 100 : 0;\n               }\n            }\n            if(this." + text2 + " != undefined)\n            {\n               var __hv = __o.currentHealthValue;\n               if(this.__hv != undefined && __hv < this.__hv - 0.5 && __hv > 0)\n               {\n                  this.__fa = 100;\n               }\n               this.__hv = __hv;\n               if(this.__fa > 0)\n               {\n                  this.__fa = this.__fa - 7;\n                  this." + text2 + "._alpha = this.__fa > 0 ? this.__fa : 0;\n               }\n            }\n         };\n         __mgBd.onEnterFrame();\n      }";
		return InsertAtFnEnd(s, "function SETUP_HEALTH_ARMOUR(", Block("BorderFx", "      " + text4), notes);
	}

	private static string ApplyGps(string s, MinimapTweaks t, List<string> notes)
	{
		MinimapGps minimapGps = MinimapGpsService.Normalize(t.Gps);
		if ((object)minimapGps == null)
		{
			return s;
		}
		if (minimapGps.DistanceBig != null || minimapGps.DistanceSmall != null)
		{
			s = ApplyGpsDistance(s, minimapGps, notes);
		}
		if (MinimapGpsService.LineRequested(minimapGps))
		{
			s = ApplyGpsLine(s, minimapGps, notes);
		}
		return s;
	}

	private static string GpsWord(string? word, string stock)
	{
		if (word == null)
		{
			return stock;
		}
		string text = word.Replace("\\", "").Replace("\"", "");
		if (text.Length > 0 && char.IsLetterOrDigit(text[0]))
		{
			text = " " + text;
		}
		return text;
	}

	private static string ApplyGpsDistance(string s, MinimapGps g, List<string> notes)
	{
		if (FindFnBody(s, "function formatDistance(").start < 0)
		{
			notes.Add("[Минимапа] GPS: formatDistance не найден, своя надпись расстояния пропущена.");
			return s;
		}
		Match match = Regex.Match(s, "function formatDistance\\(\\s*(\\w+)\\s*,\\s*(\\w+)\\s*\\)");
		string text = (match.Success ? match.Groups[1].Value : "arguments[0]");
		string text2 = (match.Success ? match.Groups[2].Value : "arguments[1]");
		string text3 = GpsWord(g.DistanceBig, "km");
		string text4 = GpsWord(g.DistanceBig, "mi");
		string text5 = GpsWord(g.DistanceSmall, "m");
		string text6 = GpsWord(g.DistanceSmall, "ft");
		string body = "      var __mgD = " + text + ";\n      var __mgS = \"\";\n      var __mgV = 0;\n      var __mgP = \"\";\n      var __mgI = 0;\n      if(" + text2 + " == true)\n      {\n         __mgV = __mgD / 1000;\n         if(__mgV >= 1)\n         {\n            " + Num("__mgV") + "\n            __mgS = __mgP + \"" + text3 + "\";\n         }\n         else\n         {\n            __mgS = Math.round(__mgD) + \"" + text5 + "\";\n         }\n      }\n      else\n      {\n         __mgV = __mgD * 0.0006213;\n         if(__mgV > 0.1)\n         {\n            " + Num("__mgV") + "\n            __mgS = __mgP + \"" + text4 + "\";\n         }\n         else\n         {\n            __mgS = Math.round(__mgD * 3.2808399) + \"" + text6 + "\";\n         }\n      }";
		s = ReplaceFnBody(s, "function formatDistance(", "      " + Block("GpsDist", body) + "\n      return __mgS;", notes);
		string body2 = "if(this.SATNAV.distanceTF != undefined)\n      {\n         this.SATNAV.distanceTF.wordWrap = false;\n         this.SATNAV.distanceTF.autoSize = \"left\";\n      }";
		if (FindFnBody(s, "function SET_SATNAV_DISTANCE(").start >= 0)
		{
			s = InsertAtFnStart(s, "function SET_SATNAV_DISTANCE(", Block("GpsTf", body2), notes);
		}
		return s;
		static string Num(string v)
		{
			return $"{v} = com.rockstargames.gtav.utils.ROUND_DECIMAL_PLACES.roundDecimals({v}, 2);\n            __mgP = String({v});\n" + "            __mgI = __mgP.lastIndexOf(\".\");\n            if(__mgI == -1)\n            {\n               __mgP = __mgP + \".00\";\n            }\n            else if(__mgP.length - __mgI == 2)\n            {\n               __mgP = __mgP + \"0\";\n            }";
		}
	}

	private static string ApplyGpsLine(string s, MinimapGps g, List<string> notes)
	{
		if (FindFnBody(s, "function INITIALISE(").start < 0)
		{
			notes.Add("[Минимапа] GPS: INITIALISE не найден, своя линия маршрута пропущена.");
			return s;
		}
		(int R, int G, int B) tuple = MinimapGpsService.Rgb(g.MarkerColor ?? "#A44CF2");
		int item = tuple.R;
		int item2 = tuple.G;
		int item3 = tuple.B;
		int value = (item << 16) | (item2 << 8) | item3;
		int value2 = ((item + 255) / 2 << 16) | ((item2 + 255) / 2 << 8) | ((item3 + 255) / 2);
		int value3 = (item / 2 << 16) | (item2 / 2 << 8) | (item3 / 2);
		bool flag = g.LineColorMode == "custom" && g.LineColor != null;
		string value4 = (flag ? HexNum(g.LineColor) : "0");
		string text = "if(MovieClip.prototype.__mgGpsLS == undefined)\n      {\n         MovieClip.prototype.__mgGpsLS = MovieClip.prototype.lineStyle;\n" + $"         MovieClip.prototype.__mgGpsCfg = {{w:{F(g.LineWidth)},rc:{(flag ? "true" : "false")},src:[{value},{value2},{value3}],dst:{value4}}};\n" + "         MovieClip.prototype.lineStyle = function()\n         {\n            var __a = arguments;\n            var __n = String(this._name);\n            var __p = String(this._parent._name);\n            if(__n.indexOf(\"asGpsLayer\") == 0 || __p.indexOf(\"asGpsLayer\") == 0)\n            {\n               var __c = this.__mgGpsCfg;\n               if(__a.length > 0 && __a[0] != undefined)\n               {\n                  __a[0] = __a[0] * __c.w;\n               }\n               if(__c.rc && __a.length > 1 && __a[1] != undefined)\n               {\n                  var __v = Number(__a[1]);\n                  var __k = 0;\n                  while(__k < __c.src.length)\n                  {\n                     var __s = __c.src[__k];\n                     var __d = Math.abs((__v >> 16 & 255) - (__s >> 16 & 255)) + Math.abs((__v >> 8 & 255) - (__s >> 8 & 255)) + Math.abs((__v & 255) - (__s & 255));\n                     if(__d <= 24)\n                     {\n                        __a[1] = __c.dst;\n                        break;\n                     }\n                     __k++;\n                  }\n               }\n            }\n            return this.__mgGpsLS.apply(this,__a);\n         };\n         _global.ASSetPropFlags(MovieClip.prototype,[\"__mgGpsLS\",\"__mgGpsCfg\",\"lineStyle\"],1);\n      }";
		return InsertAtFnEnd(s, "function INITIALISE(", Block("GpsLine", "      " + text), notes);
	}
}
