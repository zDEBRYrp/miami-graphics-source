using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.Fx;

internal static class FxYptXml
{
	public const string Effects = "EffectRuleDictionary";

	public const string Emitters = "EmitterRuleDictionary";

	public const string Particles = "ParticleRuleDictionary";

	public const string Textures = "TextureDictionary";

	public static readonly string[] Dicts = new string[4] { "EffectRuleDictionary", "EmitterRuleDictionary", "ParticleRuleDictionary", "TextureDictionary" };

	public const int LegacyVersion = 68;

	public static int ResourceVersion(byte[] data)
	{
		if (data.Length < 8)
		{
			return -1;
		}
		if (data[0] != 82 || data[1] != 83 || data[2] != 67 || data[3] != 55)
		{
			return -1;
		}
		return BitConverter.ToInt32(data, 4);
	}

	public static XmlDocument Export(byte[] core, string dir, string who, TracerGraftService.Report report)
	{
		Directory.CreateDirectory(dir);
		return TracerGraftService.Export(core, dir, who, report);
	}

	public static byte[] Build(XmlDocument doc, string dir)
	{
		TracerGraftService.EnsureDrawableDictionary(doc);
		return XmlYpt.GetYpt(doc, dir).Save();
	}

	public static YptFile? Load(byte[] core)
	{
		try
		{
			YptFile yptFile = new YptFile();
			yptFile.Load(core);
			return (yptFile.PtfxList == null || yptFile.ErrorMessage != null) ? null : yptFile;
		}
		catch
		{
			return null;
		}
	}

	public static bool HasForeignRefsTo(byte[] core, Func<string, bool> isSlot)
	{
		ParticleEffectRule[] array = Load(core)?.PtfxList?.EffectRuleDictionary?.EffectRules?.data_items ?? Array.Empty<ParticleEffectRule>();
		foreach (ParticleEffectRule particleEffectRule in array)
		{
			if (particleEffectRule == null || isSlot(particleEffectRule.Name?.Value ?? ""))
			{
				continue;
			}
			ParticleEventEmitter[] array2 = particleEffectRule.EventEmitters?.data_items ?? Array.Empty<ParticleEventEmitter>();
			foreach (ParticleEventEmitter particleEventEmitter in array2)
			{
				if (particleEventEmitter != null && (isSlot(particleEventEmitter.EmitterRuleName?.Value ?? "") || isSlot(particleEventEmitter.ParticleRuleName?.Value ?? "")))
				{
					return true;
				}
			}
		}
		return false;
	}

	public static HashSet<string> EffectNames(byte[] core)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		ParticleEffectRule[] array = Load(core)?.PtfxList?.EffectRuleDictionary?.EffectRules?.data_items ?? Array.Empty<ParticleEffectRule>();
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i]?.Name?.Value;
			if (!string.IsNullOrEmpty(text))
			{
				hashSet.Add(text);
			}
		}
		return hashSet;
	}

	public static List<XmlElement> Items(XmlElement root, string dict)
	{
		return root.SelectNodes(dict + "/Item").OfType<XmlElement>().ToList();
	}

	public static string NameOf(XmlNode item)
	{
		return item.SelectSingleNode("Name")?.InnerText ?? "";
	}

	public static XmlElement? Find(XmlElement root, string dict, string name)
	{
		foreach (XmlElement item in Items(root, dict))
		{
			if (NameOf(item) == name)
			{
				return item;
			}
		}
		return null;
	}

	public static XmlElement DictNode(XmlDocument doc, string dict)
	{
		XmlElement documentElement = doc.DocumentElement;
		if (documentElement.SelectSingleNode(dict) is XmlElement result)
		{
			return result;
		}
		XmlElement xmlElement = doc.CreateElement(dict);
		documentElement.AppendChild(xmlElement);
		return xmlElement;
	}
}
