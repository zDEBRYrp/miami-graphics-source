using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxLampFxBuilder
{
	public const string Prefix = "mg_lamp_";

	public const string EffectName = "mg_lamp_fx";

	public const string ImageTexture = "mg_lamp_t_img";

	public const string CodeVersion = "lampfx-1";

	public const int CacheLimit = 4;

	public static bool IsLampEntry(string name)
	{
		return name.StartsWith("mg_lamp_", StringComparison.OrdinalIgnoreCase);
	}

	public static string MotionEffect(string motion)
	{
		if (!(motion == "circle"))
		{
			if (motion == "float")
			{
				return "ent_amb_dust_motes";
			}
			return "ent_amb_falling_cherry_bloss";
		}
		return "ent_amb_butterflys_swarm";
	}

	public static string SpriteEffect(string sprite)
	{
		if (!(sprite == "snow"))
		{
			if (sprite == "butterfly")
			{
				return "ent_amb_butterflys_swarm";
			}
			return "ent_amb_falling_cherry_bloss";
		}
		return "env_snow_flakes";
	}

	public static string Sig(FxLampFxPart? part, byte[]? image)
	{
		if (part != null)
		{
			return "lampfx-1:" + part.Json() + ((image != null) ? (":" + FxSlotBuilder.Sha(image).Substring(0, 16)) : "");
		}
		return "";
	}

	public static byte[] Build(byte[] baseCore, FxLampFxPart? part, byte[]? imagePng, string? cacheDir, string where, out FxLampFxReport report)
	{
		report = new FxLampFxReport();
		if (FxYptXml.ResourceVersion(baseCore) != 68)
		{
			throw new FxException("needLegacy");
		}
		part = FxLampFxPart.Normalize(part);
		if (part == null && !FxYptXml.EffectNames(baseCore).Any(IsLampEntry))
		{
			report.Unchanged = true;
			return baseCore;
		}
		if (part?.Sprite == "image" && imagePng == null)
		{
			throw new FxException("lampFxImage");
		}
		string text = null;
		if (cacheDir != null)
		{
			string text2 = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(Sig(part, imagePng)))).ToLowerInvariant().Substring(0, 16);
			text = Path.Combine(cacheDir, "lampfx_" + FxSlotBuilder.Sha(baseCore).Substring(0, 16).ToLowerInvariant() + "_" + text2 + ".ypt");
			if (File.Exists(text) && File.Exists(text + ".txt"))
			{
				try
				{
					byte[] array = File.ReadAllBytes(text);
					if (FxYptXml.ResourceVersion(array) == 68)
					{
						File.SetLastWriteTimeUtc(text, DateTime.UtcNow);
						report.FromCache = true;
						string text3 = File.ReadAllText(text + ".txt").Trim();
						report.Built = text3 == "b";
						if (text3.StartsWith("m\t", StringComparison.Ordinal))
						{
							FxLampFxReport obj = report;
							string text4 = text3;
							obj.Missing = text4.Substring(2, text4.Length - 2);
						}
						return array;
					}
				}
				catch
				{
				}
			}
		}
		string text5 = Path.Combine(Path.GetTempPath(), "mg_lampfx_" + Guid.NewGuid().ToString("N"));
		string dir = Path.Combine(text5, "base");
		string dir2 = Path.Combine(text5, "check");
		try
		{
			XmlDocument xmlDocument;
			try
			{
				xmlDocument = FxYptXml.Export(baseCore, dir, "база", new TracerGraftService.Report());
			}
			catch (Exception ex)
			{
				throw new FxException("coreUnreadable", ("where", where), ("message", ex.Message));
			}
			XmlElement? documentElement = xmlDocument.DocumentElement;
			report.Stripped = Strip(xmlDocument, where);
			int count = FxYptXml.Items(documentElement, "EffectRuleDictionary").Count;
			if (part != null)
			{
				report.Missing = Compose(xmlDocument, dir, part, imagePng);
				report.Built = report.Missing == null;
			}
			byte[] array2;
			try
			{
				array2 = FxYptXml.Build(xmlDocument, dir);
			}
			catch (Exception ex2)
			{
				throw new FxException("slotCheck", ("what", "mg_lamp: " + ex2.Message));
			}
			if (FxYptXml.ResourceVersion(array2) != 68)
			{
				throw new FxException("slotCheck", ("what", "mg_lamp: версия ресурса не 68"));
			}
			XmlDocument xmlDocument2;
			try
			{
				xmlDocument2 = FxYptXml.Export(array2, dir2, "итог", new TracerGraftService.Report());
			}
			catch (Exception ex3)
			{
				throw new FxException("slotCheck", ("what", "mg_lamp: CodeWalker не перечитал итог: " + ex3.Message));
			}
			XmlElement documentElement2 = xmlDocument2.DocumentElement;
			int num = count + (report.Built ? 1 : 0);
			if (FxYptXml.Items(documentElement2, "EffectRuleDictionary").Count != num)
			{
				throw new FxException("slotCheck", ("what", $"mg_lamp: правил эффектов {FxYptXml.Items(documentElement2, "EffectRuleDictionary").Count}, ждали {num}"));
			}
			if (report.Built)
			{
				if (FxYptXml.Find(documentElement2, "EffectRuleDictionary", "mg_lamp_fx") == null)
				{
					throw new FxException("slotCheck", ("what", "mg_lamp_fx нет в итоге"));
				}
				if (part.Sprite == "image" && FxYptXml.Find(documentElement2, "TextureDictionary", "mg_lamp_t_img") == null)
				{
					throw new FxException("slotCheck", ("what", "лист mg_lamp_t_img нет в итоге"));
				}
			}
			if (text != null)
			{
				SaveCache(text, array2, report, cacheDir);
			}
			Console.WriteLine($"[FxLampFx] {where}: {(report.Built ? $"{"mg_lamp_fx"} ({part.Sprite}, {part.Motion})" : ((report.Missing != null) ? ("нет основы " + report.Missing) : "без частиц"))}, снято прошлых {report.Stripped}");
			return array2;
		}
		finally
		{
			try
			{
				Directory.Delete(text5, recursive: true);
			}
			catch
			{
			}
		}
	}

	internal static int Strip(XmlDocument doc, string where)
	{
		XmlElement documentElement = doc.DocumentElement;
		foreach (XmlElement item in from i in FxYptXml.Items(documentElement, "EffectRuleDictionary")
			where !IsLampEntry(FxYptXml.NameOf(i))
			select i)
		{
			foreach (XmlNode item2 in item.SelectNodes("EventEmitters/Item/EmitterRule | EventEmitters/Item/ParticleRule"))
			{
				if (IsLampEntry(item2.InnerText))
				{
					throw new FxException("foreignSlot", ("name", FxYptXml.NameOf(item)), ("where", where));
				}
			}
		}
		foreach (XmlElement item3 in from i in FxYptXml.Items(documentElement, "ParticleRuleDictionary")
			where !IsLampEntry(FxYptXml.NameOf(i))
			select i)
		{
			foreach (XmlNode item4 in item3.SelectNodes("EffectSpawnerAtRatio/EffectRule | EffectSpawnerOnCollision/EffectRule"))
			{
				if (IsLampEntry(item4.InnerText))
				{
					throw new FxException("foreignSlot", ("name", FxYptXml.NameOf(item3)), ("where", where));
				}
			}
			foreach (XmlNode item5 in item3.SelectNodes(".//TextureName"))
			{
				if (IsLampEntry(item5.InnerText))
				{
					throw new FxException("foreignSlot", ("name", FxYptXml.NameOf(item3)), ("where", where));
				}
			}
		}
		int num = 0;
		string[] dicts = FxYptXml.Dicts;
		foreach (string dict in dicts)
		{
			foreach (XmlElement item6 in FxYptXml.Items(documentElement, dict))
			{
				if (IsLampEntry(FxYptXml.NameOf(item6)))
				{
					item6.ParentNode.RemoveChild(item6);
					num++;
				}
			}
		}
		return num;
	}

	private static string? Compose(XmlDocument doc, string dir, FxLampFxPart part, byte[]? imagePng)
	{
		XmlElement documentElement = doc.DocumentElement;
		string text = MotionEffect(part.Motion);
		XmlElement xmlElement = FindCi(documentElement, "EffectRuleDictionary", text);
		if (xmlElement == null)
		{
			return text;
		}
		string text2 = SpriteEffect(part.Sprite);
		XmlNode? xmlNode = FindCi(documentElement, "EffectRuleDictionary", text2)?.SelectSingleNode("EventEmitters/Item");
		XmlNode xmlNode2 = xmlNode?.SelectSingleNode("EmitterRule");
		XmlElement xmlElement2 = ((xmlNode2 != null) ? FindCi(documentElement, "EmitterRuleDictionary", xmlNode2.InnerText) : null);
		XmlNode xmlNode3 = xmlNode?.SelectSingleNode("ParticleRule");
		XmlElement xmlElement3 = ((xmlNode3 != null) ? FindCi(documentElement, "ParticleRuleDictionary", xmlNode3.InnerText) : null);
		if (xmlElement3 == null || xmlElement2 == null)
		{
			return text2;
		}
		string result = text2;
		string text3;
		if (part.Sprite == "image")
		{
			text3 = "mg_lamp_t_img";
			AddImageTexture(doc, dir, FxLampFxImage.Dds(imagePng));
		}
		else
		{
			text3 = FxFireClassify.DiffuseOf(xmlElement3);
		}
		if (text3 == null)
		{
			return result;
		}
		XmlElement xmlElement4 = (XmlElement)xmlElement.CloneNode(deep: true);
		xmlElement4.SelectSingleNode("Name").InnerText = "mg_lamp_fx";
		int num = 0;
		foreach (XmlElement item4 in xmlElement4.SelectNodes("EventEmitters/Item").OfType<XmlElement>())
		{
			int num2 = num++;
			XmlNode xmlNode4 = item4.SelectSingleNode("EmitterRule");
			XmlNode xmlNode5 = item4.SelectSingleNode("ParticleRule");
			XmlElement xmlElement5 = ((xmlNode4 != null) ? FindCi(documentElement, "EmitterRuleDictionary", xmlNode4.InnerText) : null);
			XmlElement xmlElement6 = ((xmlNode5 != null) ? FindCi(documentElement, "ParticleRuleDictionary", xmlNode5.InnerText) : null);
			if (xmlElement5 == null || xmlElement6 == null)
			{
				return xmlNode4?.InnerText ?? text;
			}
			XmlElement xmlElement7 = (XmlElement)xmlElement5.CloneNode(deep: true);
			string innerText = "mg_lamp_fx_e" + num2.ToString(CultureInfo.InvariantCulture);
			xmlElement7.SelectSingleNode("Name").InnerText = innerText;
			ScaleKfp(xmlElement7, "spawnRateOverTime", part.Count);
			FxYptXml.DictNode(doc, "EmitterRuleDictionary").AppendChild(xmlElement7);
			xmlNode4.InnerText = innerText;
			foreach (XmlElement item5 in item4.SelectNodes("EvolutionList/EvolvedKeyframeProps/Item[Name='ptxEmitterRule:m_spawnRateOverTimeKFP']"))
			{
				if (!((item5.SelectSingleNode("BlendMode") as XmlElement)?.GetAttribute("value") == "1"))
				{
					continue;
				}
				foreach (XmlElement item6 in item5.SelectNodes("Items/Item/Keyframes/Item/KeyframeValue"))
				{
					Scale(item6, part.Count, x: true, y: true, z: false, w: false);
				}
			}
			XmlElement xmlElement9 = (XmlElement)xmlElement6.CloneNode(deep: true);
			string innerText2 = "mg_lamp_fx_p" + num2.ToString(CultureInfo.InvariantCulture);
			xmlElement9.SelectSingleNode("Name").InnerText = innerText2;
			double kSize = SizeScalar(xmlElement2) / Math.Max(1E-06, SizeScalar(xmlElement5));
			TuneParticle(xmlElement9, xmlElement3, text3, part, kSize);
			FxYptXml.DictNode(doc, "ParticleRuleDictionary").AppendChild(xmlElement9);
			xmlNode5.InnerText = innerText2;
			if (part.Colour == null)
			{
				continue;
			}
			(double R, double G, double B) tuple = FxDoc.Rgb(part.Colour);
			double item = tuple.R;
			double item2 = tuple.G;
			double item3 = tuple.B;
			uint num3 = 0xFF000000u | ((uint)Math.Round(item * 255.0) << 16) | ((uint)Math.Round(item2 * 255.0) << 8) | (uint)Math.Round(item3 * 255.0);
			string[] array = new string[2] { "ColourTintMin", "ColourTintMax" };
			foreach (string xpath in array)
			{
				if (item4.SelectSingleNode(xpath) is XmlElement xmlElement10)
				{
					xmlElement10.SetAttribute("value", "0x" + num3.ToString("X8", CultureInfo.InvariantCulture));
				}
			}
		}
		FxYptXml.DictNode(doc, "EffectRuleDictionary").AppendChild(xmlElement4);
		return null;
	}

	private static void TuneParticle(XmlElement pn, XmlElement spritePn, string spriteTex, FxLampFxPart part, double kSize)
	{
		string text = FxFireClassify.DiffuseOf(pn);
		if (text != null)
		{
			foreach (XmlNode item in pn.SelectNodes(".//TextureName"))
			{
				if (string.Equals(item.InnerText, text, StringComparison.OrdinalIgnoreCase))
				{
					item.InnerText = spriteTex;
				}
			}
		}
		bool flag = part.Sprite == "image";
		string[] array = new string[2] { "TexFrameIDMin", "TexFrameIDMax" };
		foreach (string xpath in array)
		{
			if (pn.SelectSingleNode(xpath) is XmlElement xmlElement)
			{
				xmlElement.SetAttribute("value", flag ? "0" : ((spritePn.SelectSingleNode(xpath) as XmlElement)?.GetAttribute("value") ?? "0"));
			}
		}
		XmlElement xmlElement2 = pn.SelectSingleNode("AllBehaviours") as XmlElement;
		XmlNode xmlNode2 = FxControls.Behaviour(pn, "AnimateTexture");
		XmlNode xmlNode3 = (flag ? null : FxControls.Behaviour(spritePn, "AnimateTexture"));
		if (xmlNode2 != null && xmlNode3 == null)
		{
			xmlNode2.ParentNode.RemoveChild(xmlNode2);
		}
		else if (xmlNode3 != null && xmlElement2 != null)
		{
			XmlNode newChild = pn.OwnerDocument.ImportNode(xmlNode3, deep: true);
			if (xmlNode2 != null)
			{
				xmlElement2.ReplaceChild(newChild, xmlNode2);
			}
			else
			{
				xmlElement2.InsertBefore(newChild, FxControls.Behaviour(pn, "Colour") ?? FxControls.Behaviour(pn, "Sprite"));
			}
		}
		XmlNode xmlNode4 = FxControls.Behaviour(pn, "Size");
		XmlNode xmlNode5 = FxControls.Behaviour(spritePn, "Size");
		if (xmlNode4 != null && xmlNode5 != null && xmlNode4 != xmlNode5)
		{
			array = new string[2] { "WhdMinKFP", "WhdMaxKFP" };
			foreach (string text2 in array)
			{
				if (!(xmlNode4.SelectSingleNode(text2 + "/Keyframes") is XmlElement xmlElement3) || !(xmlNode5.SelectSingleNode(text2 + "/Keyframes") is XmlElement node))
				{
					continue;
				}
				XmlElement xmlElement4 = (XmlElement)pn.OwnerDocument.ImportNode(node, deep: true);
				xmlElement3.ParentNode.ReplaceChild(xmlElement4, xmlElement3);
				foreach (XmlElement item2 in xmlElement4.SelectNodes("Item/KeyframeValue"))
				{
					Scale(item2, kSize * part.Size, x: true, y: true, z: true, w: false);
				}
			}
		}
		if (part.Colour != null)
		{
			XmlNode xmlNode6 = FxControls.Behaviour(pn, "Colour");
			if (xmlNode6 != null && xmlNode6.SelectSingleNode("RGBCanTint") is XmlElement xmlElement5)
			{
				xmlElement5.SetAttribute("value", "1");
			}
		}
	}

	private static double SizeScalar(XmlElement emitter)
	{
		if (!(emitter.SelectSingleNode("KeyframeProps/Item[Name='ptxEmitterRule:m_sizeScalarKFP']/Keyframes/Item/KeyframeValue") is XmlElement xmlElement) || !double.TryParse(xmlElement.GetAttribute("x"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || !(result > 0.0))
		{
			return 100.0;
		}
		return result;
	}

	private static void AddImageTexture(XmlDocument doc, string dir, byte[] dds)
	{
		XmlElement documentElement = doc.DocumentElement;
		XmlElement xmlElement = FindCi(documentElement, "TextureDictionary", "ptfx_snow_flake") ?? FxYptXml.Items(documentElement, "TextureDictionary").First();
		XmlElement tn = (XmlElement)xmlElement.CloneNode(deep: true);
		tn.SelectSingleNode("Name").InnerText = "mg_lamp_t_img";
		tn.SelectSingleNode("FileName").InnerText = "mg_lamp_t_img.dds";
		Set("Width", 128.ToString(CultureInfo.InvariantCulture));
		Set("Height", 128.ToString(CultureInfo.InvariantCulture));
		Set("MipLevels", 6.ToString(CultureInfo.InvariantCulture));
		if (tn.SelectSingleNode("Format") is XmlElement xmlElement2)
		{
			xmlElement2.InnerText = "D3DFMT_DXT5";
		}
		File.WriteAllBytes(Path.Combine(dir, "mg_lamp_t_img.dds"), dds);
		FxYptXml.DictNode(doc, "TextureDictionary").AppendChild(tn);
		void Set(string tag, string v)
		{
			if (tn.SelectSingleNode(tag) is XmlElement xmlElement3)
			{
				xmlElement3.SetAttribute("value", v);
			}
		}
	}

	private static void ScaleKfp(XmlElement em, string prop, double k)
	{
		if (Math.Abs(k - 1.0) < 1E-09)
		{
			return;
		}
		foreach (XmlElement item in em.SelectNodes("KeyframeProps/Item[Name='ptxEmitterRule:m_" + prop + "KFP']/Keyframes/Item/KeyframeValue"))
		{
			Scale(item, k, x: true, y: true, z: false, w: false);
		}
	}

	private static void Scale(XmlElement kv, double k, bool x, bool y, bool z, bool w)
	{
		if (x)
		{
			One("x");
		}
		if (y)
		{
			One("y");
		}
		if (z)
		{
			One("z");
		}
		if (w)
		{
			One("w");
		}
		void One(string a)
		{
			if (double.TryParse(kv.GetAttribute(a), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				kv.SetAttribute(a, FxControls.F(result * k));
			}
		}
	}

	private static XmlElement? FindCi(XmlElement root, string dict, string name)
	{
		return FxYptXml.Find(root, dict, name) ?? FxYptXml.Items(root, dict).FirstOrDefault((XmlElement i) => string.Equals(FxYptXml.NameOf(i), name, StringComparison.OrdinalIgnoreCase));
	}

	private static void SaveCache(string file, byte[] data, FxLampFxReport rep, string dir)
	{
		try
		{
			Directory.CreateDirectory(dir);
			File.WriteAllBytes(file + ".tmp", data);
			File.Move(file + ".tmp", file, overwrite: true);
			string path = file + ".txt";
			string? contents;
			if (rep.Built)
			{
				contents = "b";
			}
			else
			{
				contents = ((rep.Missing != null) ? ("m\t" + rep.Missing) : "-");
			}
			File.WriteAllText(path, contents);
			foreach (FileInfo item in (from f in new DirectoryInfo(dir).EnumerateFiles("lampfx_*.ypt")
				orderby f.LastWriteTimeUtc descending
				select f).Skip(4))
			{
				try
				{
					item.Delete();
					File.Delete(item.FullName + ".txt");
				}
				catch
				{
				}
			}
		}
		catch (Exception ex)
		{
			Console.WriteLine("[FxLampFx] кеш не записан: " + ex.Message);
		}
	}
}
