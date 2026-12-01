using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services;

public static class ReticleAnimScript
{
	public const string HitFx = "MG_HIT_FX";

	private const string Alpha = "MG_ANIM_ALPHA";

	private const string AlphaTo = "MG_ANIM_TO";

	private const string Appear = "MG_ANIM_APPEAR";

	private const string HitRestore = "MG_HIT_FX_RESTORE";

	private const string CycleStart = "MG_CYCLE_START";

	private const string CycleTick = "MG_CYCLE_TICK";

	private const string ReloadStart = "MG_RELOAD_START";

	private const string ReloadDone = "MG_RELOAD_DONE";

	private const string ReloadStyle = "MG_RELOAD_STYLE";

	private const string ReloadTick = "MG_RELOAD_TICK";

	private const string ReloadDraw = "MG_RELOAD_DRAW";

	private const string ReloadArc = "MG_RELOAD_ARC";

	private const string PrevAlpha = "this.mgPrevA = this.reticleMC.reticle._alpha;";

	private static readonly string[] OwnFunctions = new string[13]
	{
		"MG_HIT_FX", "MG_HIT_FX_RESTORE", "MG_ANIM_ALPHA", "MG_ANIM_TO", "MG_ANIM_APPEAR", "MG_CYCLE_START", "MG_CYCLE_TICK", "MG_RELOAD_START", "MG_RELOAD_DONE", "MG_RELOAD_STYLE",
		"MG_RELOAD_TICK", "MG_RELOAD_DRAW", "MG_RELOAD_ARC"
	};

	public static readonly IReadOnlyDictionary<string, int> ReloadMsByGroup = new Dictionary<string, int>
	{
		["453432689"] = 1500,
		["1358501004"] = 2000,
		["-1105352287"] = 2300,
		["1234424921"] = 3000
	};

	public const int ReloadMsDefault = 2000;

	public static string Strip(string s)
	{
		string[] ownFunctions = OwnFunctions;
		foreach (string text in ownFunctions)
		{
			s = RemoveFunction(s, "function " + text + "(");
		}
		s = Regex.Replace(s, "this\\.MG_ANIM_ALPHA\\(([^;]*?),\\s*\\d+\\);", (Match m) => "this.reticleMC.reticle._alpha = " + m.Groups[1].Value + ";");
		s = Regex.Replace(s, "\\r?\\n[ \\t]*this\\.(?:MG_HIT_FX|MG_ANIM_APPEAR|MG_ANIM_TO|MG_CYCLE_START|MG_RELOAD_START|MG_RELOAD_DONE|MG_RELOAD_STYLE)\\([^;\\r\\n]*\\);", "");
		s = Regex.Replace(s, "\\r?\\n[ \\t]*this\\.mgLockP = [^;\\r\\n]*;", "");
		s = Regex.Replace(s, "\\r?\\n[ \\t]*" + Regex.Escape("this.mgPrevA = this.reticleMC.reticle._alpha;"), "");
		return s;
	}

	internal static string F(double v)
	{
		return Math.Round(v, 3).ToString("0.###", CultureInfo.InvariantCulture);
	}

	public static string Apply(string s, ReticleAnimSpec? anim, ReticleReloadSpec? reload, bool hitMarkerOff = false)
	{
		s = Strip(s);
		ReticleAnimSpec reticleAnimSpec = anim?.Clamped();
		ReticleReloadSpec reticleReloadSpec = reload?.Clamped();
		bool flag = reticleAnimSpec?.IsActive ?? false;
		bool flag2 = reticleReloadSpec?.IsActive ?? false;
		if (!flag && !flag2 && !hitMarkerOff)
		{
			return s;
		}
		if (!flag)
		{
			reticleAnimSpec = null;
		}
		StringBuilder fns = new StringBuilder();
		int num = (((object)reticleAnimSpec != null) ? ((int)Math.Round(reticleAnimSpec.FadeMs)) : 0);
		int num2 = (((object)reticleAnimSpec != null) ? ((int)Math.Round(reticleAnimSpec.AppearMs)) : 0);
		Fn("MG_ANIM_ALPHA", "target, ms", "{\nvar _mgR = this.reticleMC.reticle;\nif(typeof _mgR != \"movieclip\")\n{\nreturn undefined;\n}\nif(ms <= 0)\n{\n_mgR._alpha = target;\nreturn undefined;\n}\ncom.rockstargames.ui.tweenStar.TweenStarLite.to(_mgR,ms / 1000,{_alpha:target});\n}");
		Fn("MG_ANIM_TO", "ms", "{\nvar _mgR = this.reticleMC.reticle;\nif(typeof _mgR != \"movieclip\")\n{\nreturn undefined;\n}\nvar _mgT = _mgR._alpha;\nif(this.mgPrevA != undefined)\n{\n_mgR._alpha = this.mgPrevA;\n}\nthis.mgPrevA = undefined;\nthis.MG_ANIM_ALPHA(_mgT,ms);\n}");
		Fn("MG_ANIM_APPEAR", "", "{\n" + ((num2 > 0) ? ("var _mgR = this.reticleMC.reticle;\nif(typeof _mgR != \"movieclip\")\n{\nreturn undefined;\n}\nvar _mgT = _mgR._alpha;\n_mgR._alpha = 0;\nthis.MG_ANIM_ALPHA(_mgT," + num2 + ");\n") : "") + "}");
		if (num > 0)
		{
			s = TweenAround(s, "function START_DIM_RETICLE(params)", num);
		}
		if (num2 > 0)
		{
			s = TweenAround(s, "function RESET_RETICLE()", num2);
		}
		bool flag3 = reticleAnimSpec?.HitPulse ?? false;
		bool flag4 = reticleAnimSpec?.HitFlash ?? false;
		bool flag5 = reticleAnimSpec?.CycleOn ?? false;
		var (num3, num4, num5) = Rgb(reticleAnimSpec?.HitColor, (r: 255, g: 59, b: 59));
		int num6;
		int num7;
		int num8;
		if (!string.IsNullOrWhiteSpace(reticleAnimSpec?.KillColor))
		{
			(num6, num7, num8) = Rgb(reticleAnimSpec.KillColor, (r: num3, g: num4, b: num5));
		}
		else
		{
			int num9 = num3;
			int num10 = num4;
			int num11 = num5;
			num8 = num11;
			num7 = num10;
			num6 = num9;
		}
		Fn("MG_HIT_FX", "params", "{\nvar _mgK = params[0];\n" + (hitMarkerOff ? "this.hitmarker._visible = false;\nthis.reticleMC.hitmarkerMC._visible = false;\n" : "") + (flag3 ? ("var _mgM = this.reticleMC;\ncom.rockstargames.ui.tweenStar.TweenStarLite.removeTweenOf(_mgM);\n_mgM._alpha = " + F(100.0 - reticleAnimSpec.PulseStrength) + ";\ncom.rockstargames.ui.tweenStar.TweenStarLite.to(_mgM," + F(reticleAnimSpec.PulseMs / 1000.0) + ",{_alpha:100});\n") : "") + (flag4 ? ("var _mgR = this.reticleMC.reticle;\nif(typeof _mgR == \"movieclip\")\n{\nvar _mgA = _mgR._alpha;\nthis.mgFlashOn = true;\nif(_mgK == 1)\n{\ncom.rockstargames.ui.utils.Colour.Colourise(_mgR," + num6 + "," + num7 + "," + num8 + ",_mgA);\n}\nelse\n{\ncom.rockstargames.ui.utils.Colour.Colourise(_mgR," + num3 + "," + num4 + "," + num5 + ",_mgA);\n}\nvar _mgD = this.CONTENT.mgFxMC;\nif(_mgD == undefined)\n{\n_mgD = this.CONTENT.createEmptyMovieClip(\"mgFxMC\",1047010);\n}\ncom.rockstargames.ui.tweenStar.TweenStarLite.removeTweenOf(_mgD);\ncom.rockstargames.ui.tweenStar.TweenStarLite.delayCall(_mgD," + F(reticleAnimSpec.FlashMs / 1000.0) + ",{onComplete:this.MG_HIT_FX_RESTORE,onCompleteScope:this});\n}\n") : "") + "}");
		if (flag4)
		{
			Fn("MG_HIT_FX_RESTORE", "", "{\nthis.mgFlashOn = false;\nvar _mgR = this.reticleMC.reticle;\nif(typeof _mgR != \"movieclip\")\n{\nreturn undefined;\n}\nvar _mgA = _mgR._alpha;\nif(this.mgLockP != undefined && this.mgLockP[0] != -1 && this.mgLockP[0] != 3)\n{\nthis.SET_RETICLE_LOCKON_TYPE(this.mgLockP);\n}\nelse if(this.MG_APPLY_GROUP_COLOUR != undefined)\n{\nthis.MG_APPLY_GROUP_COLOUR();\n}\nelse\n{\ncom.rockstargames.ui.utils.Colour.Colourise(_mgR,this.DEFAULT_COLOUR[0],this.DEFAULT_COLOUR[1],this.DEFAULT_COLOUR[2],this.DEFAULT_COLOUR[3]);\n}\n_mgR._alpha = _mgA;\n}");
		}
		if (flag5)
		{
			Fn("MG_CYCLE_START", "", "{\nvar _mgC = this.reticleMC.mgCycMC;\nif(_mgC == undefined)\n{\n_mgC = this.reticleMC.createEmptyMovieClip(\"mgCycMC\",1047040);\n}\n_mgC.mgOwner = this;\n_mgC.onEnterFrame = function()\n{\nthis.mgOwner.MG_CYCLE_TICK();\n};\n}");
			List<string> list = reticleAnimSpec.Cycle.Select((string c) =>
			{
				var (num15, num16, num17) = Rgb(c, (r: 255, g: 255, b: 255));
				return "[" + num15 + "," + num16 + "," + num17 + "]";
			}).ToList();
			long num12 = (long)Math.Round(reticleAnimSpec.CycleMs);
			int count = list.Count;
			Fn("MG_CYCLE_TICK", "", "{\nvar _mgR = this.reticleMC.reticle;\nif(typeof _mgR != \"movieclip\")\n{\nreturn undefined;\n}\nif(this.mgFlashOn)\n{\nreturn undefined;\n}\nif(this.mgLockP != undefined && this.mgLockP[0] != -1 && this.mgLockP[0] != 3)\n{\nreturn undefined;\n}\nvar _mgC = [" + string.Join(",", list) + "];\nvar _mgP = getTimer() % " + (num12 * count).ToString(CultureInfo.InvariantCulture) + " / " + num12.ToString(CultureInfo.InvariantCulture) + ";\nvar _mgI = Math.floor(_mgP);\nvar _mgF = _mgP - _mgI;\nvar _mgA = _mgC[_mgI % " + count + "];\nvar _mgB = _mgC[(_mgI + 1) % " + count + "];\ncom.rockstargames.ui.utils.Colour.Colourise(_mgR,Math.round(_mgA[0] + (_mgB[0] - _mgA[0]) * _mgF),Math.round(_mgA[1] + (_mgB[1] - _mgA[1]) * _mgF),Math.round(_mgA[2] + (_mgB[2] - _mgA[2]) * _mgF),_mgR._alpha);\n}");
		}
		if (flag4 | flag5)
		{
			s = InsertAtStart(s, "SET_RETICLE_LOCKON_TYPE", "this.mgLockP = [{0}[0]];");
		}
		if (flag3 | flag4 | hitMarkerOff)
		{
			s = InsertAtStart(s, "SHOW_HITMARKER", "this.MG_HIT_FX({0});", appendIfMissing: true);
			s = InsertAtStart(s, "SHOW_SNIPER_HIT", "this.MG_HIT_FX([2]);");
		}
		if (flag2)
		{
			foreach (var (name, pars, body) in ReloadFunctions(reticleReloadSpec))
			{
				Fn(name, pars, body);
			}
			s = InsertAtStart(s, "START_DIM_RETICLE", "this.MG_RELOAD_START();");
			s = InsertAtStart(s, "RESET_RETICLE", "this.MG_RELOAD_DONE();");
			s = InsertAtStart(s, "SET_RETICLE_STYLE", "this.MG_RELOAD_STYLE({0}[0]);");
			s = InsertAtStart(s, "SET_RETICLE_TYPE", "this.MG_RELOAD_START(-1);");
		}
		if (flag5)
		{
			s = InsertAfterTypeSwitch(s, "this.MG_CYCLE_START();");
		}
		if (num2 > 0)
		{
			s = InsertAfterTypeSwitch(s, "this.MG_ANIM_APPEAR();");
		}
		int num13 = s.IndexOf("function SET_RETICLE_TYPE(params)", StringComparison.Ordinal);
		if (num13 < 0)
		{
			int num14 = s.LastIndexOf('}');
			if (num14 < 0)
			{
				return s;
			}
			return s.Substring(0, num14) + "   " + fns?.ToString() + "\n" + s.Substring(num14);
		}
		return s.Substring(0, num13) + fns?.ToString() + s.Substring(num13);
		void Fn(string text, string text2, string text3)
		{
			fns.Append("function " + text + "(" + text2 + ")\n   " + text3.Replace("\n", "\n   ") + "\n   ");
		}
	}

	private static List<(string Name, string Pars, string Body)> ReloadFunctions(ReticleReloadSpec r)
	{
		(int r, int g, int b) tuple = Rgb(r.Color, (r: 255, g: 255, b: 255));
		int item = tuple.r;
		int item2 = tuple.g;
		int item3 = tuple.b;
		int num = (item << 16) | (item2 << 8) | item3;
		List<(string, int)> list = ReloadMsByGroup.Select((KeyValuePair<string, int> keyValuePair) => (Key: keyValuePair.Key, Value: keyValuePair.Value)).ToList();
		foreach (KeyValuePair<string, int> kv in r.Times ?? new Dictionary<string, int>())
		{
			int num2 = list.FindIndex(((string Key, int Value) t) => t.Key == kv.Key);
			if (num2 >= 0)
			{
				list[num2] = (kv.Key, kv.Value);
			}
			else
			{
				list.Add((kv.Key, kv.Value));
			}
		}
		string text = string.Concat(list.Select(((string Key, int Value) t) => "_mgT[\"" + t.Key + "\"] = " + t.Value + ";\n"));
		bool flag = r.Kind == "line";
		bool flag2 = r.Kind == "icon";
		double size = r.Size;
		double v = Math.Max(0.0, r.Size - r.Thickness);
		int num3 = ((!(flag | flag2)) ? r.Segments : 0);
		double num4 = ((num3 > 0) ? Math.Min(0.4 / (double)num3, 1.5 * r.Thickness / Math.Max(1.0, size) / (Math.PI * 2.0)) : 0.0);
		int trackOpacity = r.TrackOpacity;
		List<(string, string, string)> list2 = new List<(string, string, string)>();
		list2.Add(("MG_RELOAD_START", "mode", "{\nvar _mgS = this.mgReload;\nif(mode == -1)\n{\nthis.mgReload = undefined;\nthis.MG_RELOAD_DRAW(0,0,1);\nreturn undefined;\n}\nif(_mgS != undefined && _mgS.ph == 0)\n{\nreturn undefined;\n}\nvar _mgT = {};\n" + text + "var _mgL = _mgT[String(this.weaponID)];\nif(_mgL == undefined)\n{\n_mgL = " + 2000 + ";\n}\nthis.mgReload = {ph:0,t0:getTimer(),len:_mgL,k:0};\nvar _mgC = this.reticleMC.mgReloadMC;\nif(_mgC == undefined)\n{\n_mgC = this.reticleMC.createEmptyMovieClip(\"mgReloadMC\",1047020);\n}\n_mgC.mgOwner = this;\n_mgC.onEnterFrame = function()\n{\nthis.mgOwner.MG_RELOAD_TICK();\n};\n}"));
		list2.Add(("MG_RELOAD_DONE", "", "{\nvar _mgS = this.mgReload;\nif(_mgS != undefined && _mgS.ph == 0)\n{\n_mgS.ph = 1;\n_mgS.t1 = getTimer();\n_mgS.k1 = _mgS.k;\n}\n}"));
		list2.Add(("MG_RELOAD_STYLE", "st", "{\nif(st == 2 || st == 3)\n{\nthis.MG_RELOAD_START();\n}\nelse if(st == 0)\n{\nthis.MG_RELOAD_DONE();\n}\n}"));
		string text2 = (r.EndFlash ? "1 + 0.2 * Math.sin(3.141593 * (_mgE - 170) / 250)" : "1");
		list2.Add(("MG_RELOAD_TICK", "", "{\nvar _mgS = this.mgReload;\nif(_mgS == undefined)\n{\nreturn undefined;\n}\nvar _mgN = getTimer();\nvar _mgE;\nif(_mgS.ph == 0)\n{\n_mgE = _mgN - _mgS.t0;\nif(_mgE > _mgS.len * 2 + 3000)\n{\nthis.mgReload = undefined;\nthis.MG_RELOAD_DRAW(0,0,1);\nreturn undefined;\n}\n_mgS.k = Math.min(0.95,_mgE / _mgS.len);\nthis.MG_RELOAD_DRAW(_mgS.k,100,1);\nreturn undefined;\n}\n_mgE = _mgN - _mgS.t1;\nif(_mgE < 170)\n{\nthis.MG_RELOAD_DRAW(_mgS.k1 + (1 - _mgS.k1) * _mgE / 170,100,1);\n}\nelse if(_mgE < 420)\n{\nthis.MG_RELOAD_DRAW(1,100," + text2 + ");\n}\nelse if(_mgE < 720)\n{\nthis.MG_RELOAD_DRAW(1,100 * (720 - _mgE) / 300,1);\n}\nelse\n{\nthis.mgReload = undefined;\nthis.MG_RELOAD_DRAW(0,0,1);\n}\n}"));
		StringBuilder stringBuilder = new StringBuilder("{\nvar _mgC = this.reticleMC.mgReloadMC;\nif(_mgC == undefined)\n{\nreturn undefined;\n}\n_mgC.clear();\n_mgC._visible = true;\n_mgC._alpha = al;\nif(al <= 0)\n{\nreturn undefined;\n}\nvar _mgR = this.reticleMC.reticle;\nif(typeof _mgR == \"movieclip\")\n{\n_mgC._x = _mgR._x;\n_mgC._y = _mgR._y;\n}\n_mgC._xscale = this.dotScaler * sc;\n_mgC._yscale = this.dotScaler * sc;\n");
		if (flag)
		{
			double size2 = r.Size;
			double thickness = r.Thickness;
			double offsetX = r.OffsetX;
			double offsetY = r.OffsetY;
			string text3 = F(offsetX - size2);
			string text4 = F(offsetX + size2);
			string text5 = F(offsetY);
			string text6 = F(offsetY + thickness);
			stringBuilder.Append("_mgC.beginFill(" + num + "," + trackOpacity + ");\n_mgC.moveTo(" + text3 + "," + text5 + ");\n_mgC.lineTo(" + text4 + "," + text5 + ");\n_mgC.lineTo(" + text4 + "," + text6 + ");\n_mgC.lineTo(" + text3 + "," + text6 + ");\n_mgC.endFill();\nif(k > 0.001)\n{\nvar _mgX = " + text3 + " + " + F(2.0 * size2) + " * k;\n_mgC.beginFill(" + num + ",100);\n_mgC.moveTo(" + text3 + "," + text5 + ");\n_mgC.lineTo(_mgX," + text5 + ");\n_mgC.lineTo(_mgX," + text6 + ");\n_mgC.lineTo(" + text3 + "," + text6 + ");\n_mgC.endFill();\n}\n");
		}
		else if (flag2)
		{
			double num5 = r.Size * 0.55;
			double size3 = r.Size;
			string text7 = F(r.OffsetX - num5 / 2.0);
			string text8 = F(r.OffsetX + num5 / 2.0);
			string text9 = F(r.OffsetY - size3 / 2.0);
			string text10 = F(r.OffsetY + size3 / 2.0);
			stringBuilder.Append("_mgC.beginFill(" + num + "," + trackOpacity + ");\n_mgC.moveTo(" + text7 + "," + text9 + ");\n_mgC.lineTo(" + text8 + "," + text9 + ");\n_mgC.lineTo(" + text8 + "," + text10 + ");\n_mgC.lineTo(" + text7 + "," + text10 + ");\n_mgC.endFill();\nif(k > 0.001)\n{\nvar _mgY = " + text10 + " - " + F(size3) + " * k;\n_mgC.beginFill(" + num + ",100);\n_mgC.moveTo(" + text7 + ",_mgY);\n_mgC.lineTo(" + text8 + ",_mgY);\n_mgC.lineTo(" + text8 + "," + text10 + ");\n_mgC.lineTo(" + text7 + "," + text10 + ");\n_mgC.endFill();\n}\n");
		}
		else if (num3 > 0)
		{
			stringBuilder.Append("var _mgI = 0;\nwhile(_mgI < " + num3 + ")\n{\nvar _mgA0 = _mgI / " + num3 + " + " + F(num4 / 2.0) + ";\nvar _mgA1 = (_mgI + 1) / " + num3 + " - " + F(num4 / 2.0) + ";\nthis.MG_RELOAD_ARC(_mgC,_mgA0,_mgA1," + num + "," + trackOpacity + ");\nif(k > _mgA0)\n{\nthis.MG_RELOAD_ARC(_mgC,_mgA0,Math.min(k,_mgA1)," + num + ",100);\n}\n_mgI++;\n}\n");
		}
		else
		{
			stringBuilder.Append("this.MG_RELOAD_ARC(_mgC,0,1," + num + "," + trackOpacity + ");\nthis.MG_RELOAD_ARC(_mgC,0,k," + num + ",100);\n");
		}
		stringBuilder.Append('}');
		list2.Add(("MG_RELOAD_DRAW", "k, al, sc", stringBuilder.ToString()));
		if (!flag && !flag2)
		{
			string text11 = F(size);
			string text12 = F(v);
			list2.Add(("MG_RELOAD_ARC", "mc, a0, a1, col, al", "{\nif(a1 - a0 <= 0.001 || al <= 0)\n{\nreturn undefined;\n}\nvar _mgN = Math.max(2,Math.ceil((a1 - a0) * 60));\nvar _mgI = 0;\nvar _mgT;\nmc.beginFill(col,al);\nwhile(_mgI <= _mgN)\n{\n_mgT = (a0 + (a1 - a0) * _mgI / _mgN) * 6.283185 - 1.570796;\nif(_mgI == 0)\n{\nmc.moveTo(" + text11 + " * Math.cos(_mgT)," + text11 + " * Math.sin(_mgT));\n}\nelse\n{\nmc.lineTo(" + text11 + " * Math.cos(_mgT)," + text11 + " * Math.sin(_mgT));\n}\n_mgI++;\n}\n_mgI = _mgN;\nwhile(_mgI >= 0)\n{\n_mgT = (a0 + (a1 - a0) * _mgI / _mgN) * 6.283185 - 1.570796;\nmc.lineTo(" + text12 + " * Math.cos(_mgT)," + text12 + " * Math.sin(_mgT));\n_mgI--;\n}\nmc.endFill();\n}"));
		}
		return list2;
	}

	internal static IReadOnlyList<(string Name, string Pars, string Body)> FunctionsFor(string s, ReticleAnimSpec? anim, ReticleReloadSpec? reload, bool hitMarkerOff)
	{
		string text = Apply(s, anim, reload, hitMarkerOff);
		List<(string, string, string)> list = new List<(string, string, string)>();
		string[] ownFunctions = OwnFunctions;
		foreach (string text2 in ownFunctions)
		{
			Match match = Regex.Match(text, "function " + text2 + "\\(([^)]*)\\)");
			if (match.Success)
			{
				var (num, num2) = FindFnBody(text, match.Value);
				list.Add((text2, match.Groups[1].Value, text.Substring(num, num2 - num + 1)));
			}
		}
		return list;
	}

	private static string TweenAround(string s, string fnSignature, int ms)
	{
		var (num, num2) = FindFnBody(s, fnSignature);
		if (num < 0)
		{
			return s;
		}
		string text = Regex.Replace(s.Substring(num, num2 - num + 1), "((\\r?\\n)([ \\t]*))(this\\.reticleMC\\.reticle\\._alpha = [^;\\r\\n]+;)", (Match m) => m.Groups[1].Value + "this.mgPrevA = this.reticleMC.reticle._alpha;" + m.Groups[2].Value + m.Groups[3].Value + m.Groups[4].Value + m.Groups[2].Value + m.Groups[3].Value + "this.MG_ANIM_TO(" + ms + ");");
		return s.Substring(0, num) + text + s.Substring(num2 + 1);
	}

	internal static string InsertAtStart(string s, string fnName, string line, bool appendIfMissing = false)
	{
		Match match = Regex.Match(s, "function " + Regex.Escape(fnName) + "\\((\\w*)\\)");
		if (!match.Success)
		{
			if (!appendIfMissing)
			{
				return s;
			}
			int num = s.LastIndexOf('}');
			if (num < 0)
			{
				return s;
			}
			return s.Substring(0, num) + "   function " + fnName + "(params)\n   {\n      " + string.Format(CultureInfo.InvariantCulture, line, "params") + "\n   }\n" + s.Substring(num);
		}
		int num2 = s.IndexOf('{', match.Index);
		if (num2 < 0)
		{
			return s;
		}
		string arg = ((match.Groups[1].Value.Length > 0) ? match.Groups[1].Value : "params");
		return s.Substring(0, num2 + 1) + "\n      " + string.Format(CultureInfo.InvariantCulture, line, arg) + s.Substring(num2 + 1);
	}

	private static string InsertAfterTypeSwitch(string s, string line)
	{
		var (num, num2) = FindFnBody(s, "function SET_RETICLE_TYPE(params)");
		if (num < 0)
		{
			return s;
		}
		string input = s.Substring(num, num2 - num + 1);
		Match match = Regex.Match(input, "this\\.MG_APPLY_GROUP_COLOUR\\(\\);");
		Match match2 = (match.Success ? match : Regex.Match(input, "this\\.reticleMC\\.gotoAndStop\\([^)]*\\);"));
		if (!match2.Success)
		{
			return s;
		}
		int num3 = num + match2.Index + match2.Length;
		return s.Substring(0, num3) + "\n      " + line + s.Substring(num3);
	}

	private static string RemoveFunction(string s, string sigPrefix)
	{
		while (true)
		{
			int num = s.IndexOf(sigPrefix, StringComparison.Ordinal);
			if (num < 0)
			{
				return s;
			}
			var (num2, num3) = FindFnBody(s, sigPrefix);
			if (num2 < 0)
			{
				break;
			}
			int i;
			for (i = num3 + 1; i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n'); i++)
			{
			}
			int num4 = s.LastIndexOf('\n', i - 1);
			s = s.Substring(0, num) + s.Substring((num4 >= num && num4 < i) ? (num4 + 1) : i).TrimStart(' ', '\t');
		}
		return s;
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

	internal static (int r, int g, int b) Rgb(string? hex, (int r, int g, int b) fallback)
	{
		if (string.IsNullOrWhiteSpace(hex))
		{
			return fallback;
		}
		string text = hex.Trim().TrimStart('#');
		if (text.Length != 6)
		{
			return fallback;
		}
		if (!int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
		{
			return fallback;
		}
		return (r: (result >> 16) & 0xFF, g: (result >> 8) & 0xFF, b: result & 0xFF);
	}
}
