using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MiamiGraphics.Core.Services.Fx;

namespace MiamiGraphics.Core.Services.Hud;

public static class HudTargetHpGfx
{
	public static readonly string[] DefaultPaths = new string[2] { "x64/patch/data/cdimages/scaleform_generic.rpf/mp_gamer_info.gfx", "x64/data/cdimages/scaleform_generic.rpf/mp_gamer_info.gfx" };

	public const string Marker = "mgTargetHp1";

	public const string MarkerPrefix = "mgTargetHp";

	public const double AnchorX = 550.0;

	public const double AnchorY = 50.0;

	private static readonly string[] Markers = new string[4] { "MP_GAMER_INFO", "healthArmour", "HealthNoArmour", "healthBar" };

	private static readonly Regex IdAttr = new Regex("^(?:spriteId|shapeId|characterID|characterId|fontId|fontID|buttonId|textId|bitmapId)$", RegexOptions.CultureInvariant);

	public static bool LooksLikeGamerInfo(byte[]? raw)
	{
		string body = ReticleBuilderService.TryGetSwfBodyText(raw);
		if (body != null)
		{
			return Markers.All((string m) => body.Contains(m, StringComparison.Ordinal));
		}
		return false;
	}

	public static bool HasOurs(byte[]? raw)
	{
		return ReticleBuilderService.TryGetSwfBodyText(raw)?.Contains("mgTargetHp", StringComparison.Ordinal) ?? false;
	}

	public static string CacheKey(byte[] baseGfx, HudTargetHpPart part)
	{
		return FxJournal.Sha(Encoding.UTF8.GetBytes($"{"mgTargetHp1"}|{FxJournal.Sha(baseGfx)}|{part.Json()}")).Substring(0, 32).ToLowerInvariant();
	}

	public static byte[] Build(byte[] baseGfx, HudTargetHpPart part, string java, string ffdecJar)
	{
		if (!LooksLikeGamerInfo(baseGfx))
		{
			throw new HudException("notGamerInfo");
		}
		if (HasOurs(baseGfx))
		{
			throw new HudException("alreadyOurs");
		}
		FxKillSignBuilder.Tool ff = new FxKillSignBuilder.Tool(java, ffdecJar, "targetHpTool");
		string text = Path.Combine(Path.GetTempPath(), "mg_thp_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Path.Combine(text, "t.swf");
			string text3 = Path.Combine(text, "t.xml");
			string text4 = Path.Combine(text, "o.swf");
			File.WriteAllBytes(text2, FxKillSignBuilder.SwapHeader(baseGfx, toSwf: true));
			try
			{
				FxKillSignBuilder.Run(ff, "swf2xml", "-swf2xml", text2, text3);
			}
			catch (FxException)
			{
				throw new HudException("tool", ("step", "swf2xml"));
			}
			if (!File.Exists(text3))
			{
				throw new HudException("tool", ("step", "swf2xml"));
			}
			XDocument doc = XDocument.Load(text3, LoadOptions.None);
			Patch(doc, part);
			try
			{
				FxKillSignBuilder.SaveXmlSwf(ff, doc, Path.Combine(text, "gen.xml"), text4);
			}
			catch (FxException)
			{
				throw new HudException("tool", ("step", "xml2swf"));
			}
			if (!File.Exists(text4))
			{
				throw new HudException("tool", ("step", "xml2swf"));
			}
			byte[] array = FxKillSignBuilder.SwapHeader(File.ReadAllBytes(text4), toSwf: false);
			if (!LooksLikeGamerInfo(array) || !HasOurs(array))
			{
				throw new HudException("tool", ("step", "check"));
			}
			return array;
		}
		finally
		{
			if (Environment.GetEnvironmentVariable("MG_THP_KEEP") == "1")
			{
				Console.WriteLine("[HudTargetHp] папка сборки: " + text);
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

	private static string Type(XElement e)
	{
		return ((string?)e.Attribute("type")) ?? "";
	}

	private static bool IsPlace(XElement e)
	{
		string text = Type(e);
		if (text == "PlaceObject2Tag" || text == "PlaceObject3Tag")
		{
			return true;
		}
		return false;
	}

	private static string? DefId(XElement e)
	{
		return ((string?)e.Attribute("spriteId")) ?? ((string?)e.Attribute("shapeId"));
	}

	public static int Patch(XDocument doc, HudTargetHpPart part)
	{
		XElement? obj = doc.Root?.Element("tags") ?? throw new HudException("layout");
		if (obj.Elements("item").Any((XElement e) => Type(e) == "ExportAssetsTag" && (e.Element("names")?.Elements("item").Any((XElement n) => n.Value.StartsWith("mgTargetHp", StringComparison.Ordinal)) ?? false)))
		{
			throw new HudException("alreadyOurs");
		}
		Dictionary<string, XElement> defs = new Dictionary<string, XElement>(StringComparer.Ordinal);
		foreach (XElement item in obj.Elements("item"))
		{
			if (Type(item).StartsWith("Define", StringComparison.Ordinal))
			{
				string text = DefId(item);
				if (text != null)
				{
					defs.TryAdd(text, item);
				}
			}
		}
		XElement xElement = null;
		List<XElement> list = new List<XElement>();
		foreach (XElement item2 in defs.Values.Where((XElement d) => Type(d) == "DefineSpriteTag"))
		{
			List<XElement> list2 = Sub(item2).Where(IsPlace).ToList().Where((XElement p) =>
			{
				string text5 = (string?)p.Attribute("name");
				return (text5 == "HealthArmour" || text5 == "HealthNoArmour") ? true : false;
			})
				.ToList();
			if (list2.Count == 2 && list2.Select((XElement p) => (string?)p.Attribute("name")).Distinct().Count() == 2)
			{
				xElement = item2;
				list = list2;
				break;
			}
		}
		if (xElement == null)
		{
			throw new HudException("layout");
		}
		foreach (XElement item3 in list)
		{
			string text2 = (string?)item3.Attribute("characterId");
			if (text2 == null || !defs.TryGetValue(text2, out XElement value) || Type(value) != "DefineSpriteTag" || !Sub(value).Any((XElement p) => IsPlace(p) && (string?)p.Attribute("name") == "healthBar"))
			{
				throw new HudException("layout");
			}
		}
		int num = 0;
		foreach (XAttribute item4 in doc.Descendants().Attributes())
		{
			if (IdAttr.IsMatch(item4.Name.LocalName) && int.TryParse(item4.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) && result < 65535)
			{
				num = Math.Max(num, result);
			}
		}
		int next = num + 1;
		List<XElement> added = new List<XElement>();
		Dictionary<string, string> cloneCache = new Dictionary<string, string>(StringComparer.Ordinal);
		int num2 = 0;
		int alphaMult = (int)Math.Round((double)part.BackOpacity / 100.0 * 256.0);
		foreach (XElement item5 in list)
		{
			XElement xElement2 = new XElement(defs[(string?)item5.Attribute("characterId")]);
			string value2 = next++.ToString(CultureInfo.InvariantCulture);
			xElement2.SetAttributeValue("spriteId", value2);
			foreach (XElement item6 in Sub(xElement2).Where(IsPlace))
			{
				string text3 = (string?)item6.Attribute("characterId");
				if (text3 == null || text3 == "0" || !defs.TryGetValue(text3, out XElement value3))
				{
					continue;
				}
				switch ((string?)item6.Attribute("name"))
				{
				case "healthBar":
					item6.SetAttributeValue("characterId", CloneRecolour(text3, part.Health));
					num2++;
					break;
				case "healthBarTrough":
					item6.SetAttributeValue("characterId", CloneRecolour(text3, part.Trough));
					num2++;
					break;
				case "armourBar":
					item6.SetAttributeValue("characterId", CloneRecolour(text3, part.Armour));
					num2++;
					break;
				case null:
					if (Type(value3).StartsWith("DefineShape", StringComparison.Ordinal))
					{
						item6.SetAttributeValue("characterId", CloneRecolour(text3, part.Back));
						SetAlpha(item6, alphaMult);
						num2++;
					}
					break;
				}
			}
			added.Add(xElement2);
			item5.SetAttributeValue("characterId", value2);
			Scale(item5, (double)part.Width / 100.0, (double)part.Thickness / 100.0, (double)(-part.Raise) * 20.0);
		}
		if (next >= 65000)
		{
			throw new HudException("layout");
		}
		string text4 = next++.ToString(CultureInfo.InvariantCulture);
		added.Add(new XElement("item", new XAttribute("type", "DefineSpriteTag"), new XAttribute("forceWriteAsLong", "true"), new XAttribute("frameCount", "1"), new XAttribute("hasEndTag", "true"), new XAttribute("spriteId", text4), new XElement("subTags", new XElement("item", new XAttribute("type", "ShowFrameTag"), new XAttribute("forceWriteAsLong", "false")))));
		added.Add(new XElement("item", new XAttribute("type", "ExportAssetsTag"), new XAttribute("forceWriteAsLong", "true"), new XElement("tags", new XElement("item", text4)), new XElement("names", new XElement("item", "mgTargetHp1"))));
		xElement.AddBeforeSelf(added);
		return num2;
		string CloneRecolour(string id, string rgb)
		{
			string key = id + "|" + rgb;
			if (cloneCache.TryGetValue(key, out string value4))
			{
				return value4;
			}
			if (!defs.TryGetValue(id, out XElement value5))
			{
				return id;
			}
			XElement xElement3 = new XElement(value5);
			string text5 = next++.ToString(CultureInfo.InvariantCulture);
			if (Type(xElement3) == "DefineSpriteTag")
			{
				xElement3.SetAttributeValue("spriteId", text5);
				foreach (XElement item7 in Sub(xElement3).Where(IsPlace))
				{
					string text6 = (string?)item7.Attribute("characterId");
					if (text6 != null && text6 != "0")
					{
						item7.SetAttributeValue("characterId", CloneRecolour(text6, rgb));
					}
				}
			}
			else
			{
				if (!Type(xElement3).StartsWith("DefineShape", StringComparison.Ordinal))
				{
					return id;
				}
				xElement3.SetAttributeValue("shapeId", text5);
				Recolour(xElement3, rgb);
			}
			added.Add(xElement3);
			cloneCache[key] = text5;
			return text5;
		}
	}

	private static IEnumerable<XElement> Sub(XElement sprite)
	{
		return sprite.Element("subTags")?.Elements("item") ?? Enumerable.Empty<XElement>();
	}

	internal static void Recolour(XElement shape, string rgb)
	{
		int num = Convert.ToInt32(rgb.Substring(1, 2), 16);
		int num2 = Convert.ToInt32(rgb.Substring(3, 2), 16);
		int num3 = Convert.ToInt32(rgb.Substring(5, 2), 16);
		foreach (XElement item in from x in shape.Descendants()
			where x.Attribute("red") != null && x.Attribute("green") != null && x.Attribute("blue") != null
			select x)
		{
			item.SetAttributeValue("red", num);
			item.SetAttributeValue("green", num2);
			item.SetAttributeValue("blue", num3);
		}
	}

	internal static void SetAlpha(XElement place, int alphaMult)
	{
		place.Element("colorTransform")?.Remove();
		if (alphaMult >= 256)
		{
			place.SetAttributeValue("placeFlagHasColorTransform", "false");
			return;
		}
		place.SetAttributeValue("placeFlagHasColorTransform", "true");
		place.Add(new XElement("colorTransform", new XAttribute("type", "CXFORMWITHALPHA"), new XAttribute("alphaAddTerm", "0"), new XAttribute("alphaMultTerm", Math.Clamp(alphaMult, 0, 256)), new XAttribute("blueAddTerm", "0"), new XAttribute("blueMultTerm", "256"), new XAttribute("greenAddTerm", "0"), new XAttribute("greenMultTerm", "256"), new XAttribute("hasAddTerms", "false"), new XAttribute("hasMultTerms", "true"), new XAttribute("nbits", "10"), new XAttribute("redAddTerm", "0"), new XAttribute("redMultTerm", "256")));
	}

	internal static void Scale(XElement place, double sx, double sy, double dyTwips)
	{
		XElement m = place.Element("matrix");
		if (m == null)
		{
			m = new XElement("matrix", new XAttribute("type", "MATRIX"), new XAttribute("hasRotate", "false"), new XAttribute("hasScale", "false"), new XAttribute("nRotateBits", "0"), new XAttribute("nScaleBits", "0"), new XAttribute("nTranslateBits", "0"), new XAttribute("rotateSkew0", "0.0"), new XAttribute("rotateSkew1", "0.0"), new XAttribute("scaleX", "0.0"), new XAttribute("scaleY", "0.0"), new XAttribute("translateX", "0"), new XAttribute("translateY", "0"));
			place.Add(m);
			place.SetAttributeValue("placeFlagHasMatrix", "true");
		}
		bool flag = (string?)m.Attribute("hasScale") == "true";
		double num = (flag ? D("scaleX") : 1.0);
		double num2 = (flag ? D("scaleY") : 1.0);
		double num3 = D("translateX");
		double num4 = D("translateY");
		m.SetAttributeValue("hasScale", "true");
		m.SetAttributeValue("scaleX", F(num * sx));
		m.SetAttributeValue("scaleY", F(num2 * sy));
		m.SetAttributeValue("translateX", (int)Math.Round(550.0 + sx * (num3 - 550.0)));
		m.SetAttributeValue("translateY", (int)Math.Round(50.0 + sy * (num4 - 50.0) + dyTwips));
		double D(string n)
		{
			if (!double.TryParse((string?)m.Attribute(n), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				return 0.0;
			}
			return result;
		}
		static string F(double v)
		{
			return v.ToString("0.0#####", CultureInfo.InvariantCulture);
		}
	}
}
