using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundPackMeta
{
	public const string LevelPackType = "EXTRACONTENT_LEVEL_PACK";

	public const string CompatPackType = "EXTRACONTENT_COMPAT_PACK";

	public string Pack { get; init; } = "";

	public string Type { get; init; } = "";

	public string Device { get; init; } = "";

	public int? SetupOrder { get; init; }

	internal Dictionary<string, bool> DataFileDisabled { get; } = new Dictionary<string, bool>(StringComparer.Ordinal);

	internal Dictionary<string, string> EnabledBy { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

	internal Dictionary<string, string> GroupOf { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public static string NormalizeDataPath(string s)
	{
		s = (s ?? "").Trim().Replace('\\', '/').ToLowerInvariant();
		int num = s.IndexOf(":/", StringComparison.Ordinal);
		if (num >= 0)
		{
			string text = s;
			int num2 = num + 2;
			s = text.Substring(num2, text.Length - num2);
		}
		s = s.TrimStart('/');
		while (s.Contains("//"))
		{
			s = s.Replace("//", "/");
		}
		if (s.StartsWith("%platform%/", StringComparison.Ordinal))
		{
			string text = s;
			int num2 = "%platform%/".Length;
			s = text.Substring(num2, text.Length - num2);
		}
		else if (s.StartsWith("x64/", StringComparison.Ordinal))
		{
			string text = s;
			s = text.Substring(4, text.Length - 4);
		}
		return Regex.Replace(s, "\\.dat\\d*(\\.rel)?$", ".dat");
	}

	public (string? ChangeSet, string? Group, bool Listed, bool Disabled) Lookup(string packInnerPath)
	{
		string key = NormalizeDataPath(packInnerPath);
		bool item = DataFileDisabled.TryGetValue(key, out var value);
		if (!EnabledBy.TryGetValue(key, out string value2))
		{
			return (ChangeSet: null, Group: null, Listed: item, Disabled: value);
		}
		string value3;
		return (ChangeSet: value2, Group: GroupOf.TryGetValue(value2, out value3) ? value3 : null, Listed: item, Disabled: value);
	}

	internal static GunSoundPackMeta Parse(string pack, string? setup2, string? content, Action<string>? log)
	{
		string type = "";
		string device = "";
		int? setupOrder = null;
		List<(string, string)> list = new List<(string, string)>();
		if (setup2 != null)
		{
			try
			{
				XElement? root = XDocument.Parse(setup2).Root;
				type = root.Element("type")?.Value.Trim() ?? "";
				device = root.Element("deviceName")?.Value.Trim() ?? "";
				if (int.TryParse((string?)root.Element("order")?.Attribute("value"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
				{
					setupOrder = result;
				}
				foreach (XElement item2 in root.Element("contentChangeSetGroups")?.Elements("Item") ?? Enumerable.Empty<XElement>())
				{
					string item = item2.Element("NameHash")?.Value.Trim() ?? "";
					foreach (XElement item3 in item2.Element("ContentChangeSets")?.Elements("Item") ?? Enumerable.Empty<XElement>())
					{
						if (item3.Value.Trim().Length > 0)
						{
							list.Add((item3.Value.Trim(), item));
						}
					}
				}
			}
			catch (Exception ex)
			{
				log?.Invoke(pack + ": setup2.xml не разобран: " + ex.Message);
			}
		}
		GunSoundPackMeta gunSoundPackMeta = new GunSoundPackMeta
		{
			Pack = pack,
			Type = type,
			Device = device,
			SetupOrder = setupOrder
		};
		foreach (var (key, value) in list)
		{
			gunSoundPackMeta.GroupOf.TryAdd(key, value);
		}
		if (content != null)
		{
			try
			{
				XElement root2 = XDocument.Parse(content).Root;
				foreach (XElement item4 in root2.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>())
				{
					string text = item4.Element("filename")?.Value;
					if (!string.IsNullOrWhiteSpace(text))
					{
						string a = (string?)item4.Element("disabled")?.Attribute("value");
						gunSoundPackMeta.DataFileDisabled.TryAdd(NormalizeDataPath(text), string.Equals(a, "true", StringComparison.OrdinalIgnoreCase));
					}
				}
				foreach (XElement item5 in root2.Element("contentChangeSets")?.Elements("Item") ?? Enumerable.Empty<XElement>())
				{
					string text2 = item5.Element("changeSetName")?.Value.Trim() ?? "";
					if (text2.Length == 0)
					{
						continue;
					}
					foreach (XElement item6 in item5.Descendants("filesToEnable"))
					{
						foreach (XElement item7 in item6.Elements("Item"))
						{
							if (item7.Value.Trim().Length > 0)
							{
								gunSoundPackMeta.EnabledBy.TryAdd(NormalizeDataPath(item7.Value), text2);
							}
						}
					}
				}
			}
			catch (Exception ex2)
			{
				log?.Invoke(pack + ": content.xml не разобран: " + ex2.Message);
			}
		}
		return gunSoundPackMeta;
	}
}
