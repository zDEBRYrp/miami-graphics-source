using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxAmmoHud
{
	public static readonly string[] DefaultTargetPaths = new string[2] { "x64/patch/data/cdimages/scaleform_generic.rpf/hud.gfx", "x64/data/cdimages/scaleform_generic.rpf/hud.gfx" };

	private static readonly string[] Markers = new string[3] { "SET_WEAPONS_AND_AMMO_FOREVER", "createComponentMovieClip", "NEW_HUD" };

	public static bool LooksLikeHudGfx(byte[]? raw)
	{
		string body = ReticleBuilderService.TryGetSwfBodyText(raw);
		if (body == null || !Markers.All((string m) => body.Contains(m, StringComparison.Ordinal)))
		{
			return false;
		}
		return !ReticleBuilderService.LooksLikeReticleGfx(raw);
	}

	public static string CacheKey(byte[] baseHud, FxAmmoPart? ammo, FxKillSignPart? sign = null)
	{
		return FxJournal.Sha(Encoding.UTF8.GetBytes($"hud{8}|{FxJournal.Sha(baseHud)}|{ammo?.Json() ?? "-"}" + ((sign != null) ? $"|ks{4}|{FxDoc.KillSignJson(sign)}" : ""))).Substring(0, 32).ToLowerInvariant();
	}

	public static byte[] Build(byte[] baseHud, FxAmmoPart? ammo, string java, string ffdecJar, FxKillSignPart? sign = null, IReadOnlyList<FxKillSignFrame>? frames = null)
	{
		return FxHudPrimary.TryHud(baseHud, ammo, sign) ?? BuildWithFfdec(baseHud, ammo, java, ffdecJar, sign, frames);
	}

	public static byte[] BuildWithFfdec(byte[] baseHud, FxAmmoPart? ammo, string java, string ffdecJar, FxKillSignPart? sign = null, IReadOnlyList<FxKillSignFrame>? frames = null)
	{
		HudCoreShadow.Ticket t = HudCoreShadow.StartHudBuild(baseHud, ammo, sign);
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			byte[] array = BuildViaFfdec(baseHud, ammo, java, ffdecJar, sign, frames);
			HudCoreShadow.Finish(t, array, null, stopwatch.ElapsedMilliseconds);
			return array;
		}
		catch (Exception ex)
		{
			HudCoreShadow.Finish(t, null, (ex is FxException ex2) ? ex2.Code : ex.GetType().Name, stopwatch.ElapsedMilliseconds);
			throw;
		}
	}

	private static byte[] BuildViaFfdec(byte[] baseHud, FxAmmoPart? ammo, string java, string ffdecJar, FxKillSignPart? sign, IReadOnlyList<FxKillSignFrame>? frames)
	{
		bool flag = FxKillSignBuilder.HasHudSign(baseHud) || FxKillSignBuilder.HasSprite(baseHud);
		if (ammo == null && sign == null && !FxAmmoScript.HasAmmo(baseHud) && !flag)
		{
			throw new ArgumentException("нечего собирать");
		}
		if (sign != null && (frames == null || frames.Count == 0))
		{
			throw new FxException("killSignImageMissing");
		}
		if (!LooksLikeHudGfx(baseHud))
		{
			throw new FxException("ammoNotHud");
		}
		FxKillSignBuilder.Tool ff = new FxKillSignBuilder.Tool(java, ffdecJar, "ammoTool");
		string text = Path.Combine(Path.GetTempPath(), "mg_hud_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Path.Combine(text, "t.swf");
			string text3 = Path.Combine(text, "scripts");
			string text4 = Path.Combine(text, "final.swf");
			File.WriteAllBytes(text2, FxKillSignBuilder.SwapHeader(baseHud, toSwf: true));
			string text5 = text2;
			double stageH = FxKillSignBuilder.HeaderStage(baseHud).H;
			double fps = 30.0;
			if (sign != null || FxKillSignBuilder.HasSprite(baseHud))
			{
				string text6 = Path.Combine(text, "t.xml");
				FxKillSignBuilder.Run(ff, "swf2xml", "-swf2xml", text2, text6);
				if (!File.Exists(text6))
				{
					throw new FxException("ammoTool", ("step", "swf2xml"));
				}
				XDocument xDocument = XDocument.Load(text6, LoadOptions.None);
				(double W, double H, double Fps) tuple = FxKillSignBuilder.StageOf(xDocument);
				double item = tuple.H;
				double item2 = tuple.Fps;
				stageH = item;
				fps = item2;
				if (sign != null)
				{
					FxKillSignBuilder.AddSprite(xDocument, sign, frames, stageH, item2);
				}
				else
				{
					FxKillSignBuilder.RemoveOld(xDocument.Root.Element("tags") ?? throw new FxException("ammoTool", ("step", "xml")));
				}
				text5 = Path.Combine(text, "shaped.swf");
				FxKillSignBuilder.SaveXmlSwf(ff, xDocument, Path.Combine(text, "gen.xml"), text5);
				if (!File.Exists(text5) || !LooksLikeHudGfx(File.ReadAllBytes(text5)))
				{
					throw new FxException("ammoTool", ("step", "xml2swf"));
				}
			}
			Directory.CreateDirectory(text3);
			FxKillSignBuilder.Run(ff, "script", "-export", "script", text3, text5);
			string text7 = (from f in Directory.GetFiles(text3, "NEW_HUD.as", SearchOption.AllDirectories)
				orderby f.Replace('\\', '/').Contains("/__Packages/", StringComparison.Ordinal) descending
				select f).FirstOrDefault() ?? throw new FxException("ammoTool", ("step", "NEW_HUD.as"));
			string[] files = Directory.GetFiles(text3, "*.as", SearchOption.AllDirectories);
			foreach (string text8 in files)
			{
				if (!string.Equals(text8, text7, StringComparison.OrdinalIgnoreCase))
				{
					File.Delete(text8);
				}
			}
			string s = File.ReadAllText(text7);
			s = ((ammo != null) ? FxAmmoScript.Patch(s, ammo) : FxAmmoScript.Strip(s));
			s = ((sign != null) ? FxKillSignBuilder.PatchHudScript(s, stageH, fps, sign) : FxKillSignBuilder.StripHudScript(s));
			File.WriteAllText(text7, s);
			FxKillSignBuilder.Run(ff, "importScript", "-importScript", text5, text4, text3);
			if (!File.Exists(text4))
			{
				throw new FxException("ammoTool", ("step", "importScript"));
			}
			byte[] array = FxKillSignBuilder.SwapHeader(File.ReadAllBytes(text4), toSwf: false);
			if (!LooksLikeHudGfx(array) || ((ammo != null) ? (!FxAmmoScript.HasCurrentAmmo(array)) : FxAmmoScript.HasAmmo(array)) || FxKillSignBuilder.HasHudSign(array) != (sign != null) || FxKillSignBuilder.HasSprite(array) != (sign != null))
			{
				throw new FxException("ammoTool", ("step", "check"));
			}
			return array;
		}
		finally
		{
			if (Environment.GetEnvironmentVariable("MG_KS_KEEP") == "1")
			{
				Console.WriteLine("[FxAmmoHud] папка сборки: " + text);
			}
			else
			{
				try
				{
					Directory.Delete(text, recursive: true);
				}
				catch
				{
				}
			}
		}
	}
}
