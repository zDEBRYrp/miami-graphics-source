using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxCoreDigest
{
	public static readonly string[] VolatileTags = new string[2] { "RandomIndex", "RefCount" };

	public Dictionary<string, string> Entries { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

	public int Count => Entries.Count;

	public static bool IsOurs(string name)
	{
		return name.StartsWith("mg_", StringComparison.OrdinalIgnoreCase);
	}

	public static FxCoreDigest Compute(XmlDocument doc, string ddsDir, Func<string, bool>? skip = null)
	{
		if (skip == null)
		{
			skip = IsOurs;
		}
		FxCoreDigest fxCoreDigest = new FxCoreDigest();
		XmlElement documentElement = doc.DocumentElement;
		string[] dicts = FxYptXml.Dicts;
		foreach (string text in dicts)
		{
			Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.Ordinal);
			foreach (XmlElement item in FxYptXml.Items(documentElement, text))
			{
				string text2 = FxYptXml.NameOf(item);
				if (!skip(text2))
				{
					dictionary.TryGetValue(text2, out var value);
					dictionary[text2] = value + 1;
					string key = text + ":" + text2 + ((value > 0) ? ("#" + value) : "");
					fxCoreDigest.Entries[key] = ((text == "TextureDictionary") ? TextureSha(item, ddsDir) : NodeSha(item));
				}
			}
		}
		return fxCoreDigest;
	}

	public static List<string> Diff(FxCoreDigest expected, FxCoreDigest actual, int max = 12)
	{
		List<string> list = new List<string>();
		foreach (var (text3, text4) in expected.Entries)
		{
			if (list.Count >= max)
			{
				break;
			}
			if (!actual.Entries.TryGetValue(text3, out string value))
			{
				list.Add(text3 + " пропало");
			}
			else if (value != text4)
			{
				list.Add(text3 + " изменилось");
			}
		}
		foreach (string key in actual.Entries.Keys)
		{
			if (list.Count >= max)
			{
				break;
			}
			if (!expected.Entries.ContainsKey(key))
			{
				list.Add(key + " лишнее");
			}
		}
		return list;
	}

	public static string NodeSha(XmlNode item)
	{
		XmlNode xmlNode = item.CloneNode(deep: true);
		string[] volatileTags = VolatileTags;
		foreach (string text in volatileTags)
		{
			foreach (XmlNode item2 in xmlNode.SelectNodes(".//" + text).Cast<XmlNode>().ToList())
			{
				item2.ParentNode?.RemoveChild(item2);
			}
		}
		return Sha(Encoding.UTF8.GetBytes(xmlNode.OuterXml));
	}

	private static string TextureSha(XmlNode item, string ddsDir)
	{
		XmlNode xmlNode = item.CloneNode(deep: true);
		XmlNode xmlNode2 = xmlNode.SelectSingleNode("FileName");
		string text = xmlNode2?.InnerText;
		if (xmlNode2 != null)
		{
			xmlNode.RemoveChild(xmlNode2);
		}
		string text2 = "nodds";
		if (!string.IsNullOrEmpty(text))
		{
			string path = Path.Combine(ddsDir, text);
			if (File.Exists(path))
			{
				text2 = Sha(File.ReadAllBytes(path));
			}
		}
		return Sha(Encoding.UTF8.GetBytes(xmlNode.OuterXml + "|" + text2));
	}

	private static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b));
	}
}
