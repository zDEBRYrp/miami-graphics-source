using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.KillFx;

public static class KillFxAnimPostFx
{
	public const string Path = "x64/data/effects/animpostfx.ymt";

	public const string Stack = "PedGunKill";

	public const uint StackHash = 2633714798u;

	public const string FlagFile = "fx_killfx_animpostfx.flag";

	public static bool Enabled()
	{
		try
		{
			return File.Exists(global::System.IO.Path.Combine(AppDataRoot.DefaultBase, "fx_killfx_animpostfx.flag"));
		}
		catch
		{
			return false;
		}
	}

	private static bool NameIs(string? text, string name)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return false;
		}
		text = text.Trim();
		if (string.Equals(text, name, StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		return string.Equals(text, "hash_" + JenkHash.GenHash(name.ToLowerInvariant()).ToString("X8", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
	}

	public static string? PatchXml(string psoXml, KillFxAnimTiming t, out int changed)
	{
		changed = 0;
		XmlDocument xmlDocument = new XmlDocument
		{
			XmlResolver = null
		};
		using (XmlReader reader = XmlReader.Create(new StringReader(psoXml), new XmlReaderSettings
		{
			DtdProcessing = DtdProcessing.Prohibit,
			XmlResolver = null
		}))
		{
			xmlDocument.Load(reader);
		}
		XmlElement xmlElement = null;
		foreach (XmlElement item in xmlDocument.SelectNodes("//RegisteredStacks/Item").OfType<XmlElement>())
		{
			if (!NameIs(item["Name"]?.InnerText, "PedGunKill"))
			{
				string text = item["Name"]?.InnerText?.Trim();
				if (text == null || !string.Equals(text, "hash_" + 2633714798u.ToString("X8", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
			}
			xmlElement = item;
			break;
		}
		if (xmlElement == null)
		{
			return null;
		}
		List<XmlElement> source = xmlElement.SelectNodes("FXStack/Layers/Item").OfType<XmlElement>().ToList();
		XmlElement xmlElement2 = source.FirstOrDefault((XmlElement l) => NameIs(l["ModifierName"]?.InnerText, "hud_def_desat_cold_kill"));
		XmlElement xmlElement3 = source.FirstOrDefault((XmlElement l) => NameIs(l["ModifierName"]?.InnerText, "hud_def_lensdistortion_subtle"));
		if (xmlElement2 == null && xmlElement3 == null)
		{
			return null;
		}
		int n0 = 0;
		Set(xmlElement2, "InDuration", t.InMs);
		Set(xmlElement2, "HoldDuration", t.HoldMs);
		Set(xmlElement2, "OutDuration", t.OutMs);
		Set(xmlElement3, "OutDuration", t.LensOutMs);
		changed = n0;
		using (StringWriter stringWriter = new StringWriter(CultureInfo.InvariantCulture))
		{
			using (XmlWriter w = XmlWriter.Create(stringWriter, new XmlWriterSettings
			{
				Indent = true,
				OmitXmlDeclaration = !psoXml.TrimStart().StartsWith("<?xml", StringComparison.Ordinal)
			}))
			{
				xmlDocument.Save(w);
			}
			return stringWriter.ToString();
		}
		void Set(XmlElement? layer, string field, uint v)
		{
			XmlElement xmlElement4 = layer?[field];
			if (xmlElement4 != null)
			{
				string text2 = Math.Min(v, 10000u).ToString(CultureInfo.InvariantCulture);
				if (xmlElement4.GetAttribute("value") != text2)
				{
					xmlElement4.SetAttribute("value", text2);
					n0++;
				}
			}
		}
	}

	public static byte[]? Patch(byte[] ymt, KillFxAnimTiming t, out int changed)
	{
		changed = 0;
		PsoFile psoFile = new PsoFile();
		psoFile.Load(ymt);
		string text = PatchXml(PsoXml.GetXml(psoFile), t, out changed);
		if (text == null)
		{
			return null;
		}
		XmlDocument xmlDocument = new XmlDocument();
		xmlDocument.XmlResolver = null;
		xmlDocument.LoadXml(text);
		return XmlPso.GetPso(xmlDocument).Save();
	}
}
