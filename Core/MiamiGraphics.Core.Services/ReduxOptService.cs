using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services;

public static class ReduxOptService
{
	public const string Marker = "miami-redux-opt-off:";

	private const string TargetChangeSet = "CCS_TITLE_UPDATE_STREAMING";

	private static readonly string[] NotOptimizationKeys = new string[23]
	{
		"zalazy", "green_zones", "mcl_ground", "prostrel", "capt_zones", "zapretki", "backpack_removal", "vector_map", "arena_majestic", "arena_gta5rp",
		"bus_stops", "banners", "gg_hangar", "gg_lift", "lamps", "megamall", "gunshop", "booths", "auchan", "bank",
		"atms", "weapons", "sounds"
	};

	private static readonly string[] MappingRiderKeys = new string[11]
	{
		"bus_stops", "banners", "gg_hangar", "gg_lift", "lamps", "megamall", "gunshop", "booths", "auchan", "bank",
		"atms"
	};

	private static readonly Dictionary<string, string[]> Blocked = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase) { ["allegri_v3"] = new string[1] { "allegri/allegri.rpf" } };

	public static IReadOnlyList<string> BlockedPaths(string? reduxId)
	{
		if (reduxId == null || !Blocked.TryGetValue(reduxId, out string[] value))
		{
			return Array.Empty<string>();
		}
		return value;
	}

	public static List<string> PathsFromShips(JsonElement? ships)
	{
		return Paths(ships, NotOptimizationKeys);
	}

	public static List<string> StandalonePathsFromShips(JsonElement? ships)
	{
		return Paths(ships, NotOptimizationKeys.Except(MappingRiderKeys).ToArray());
	}

	public static HashSet<string> OverlayPathsFromShips(JsonElement? ships)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (ships.HasValue)
		{
			JsonElement valueOrDefault = ships.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Object)
			{
				{
					foreach (string item in NotOptimizationKeys.Except(MappingRiderKeys))
					{
						if (!valueOrDefault.TryGetProperty(item, out var value) || value.ValueKind != JsonValueKind.Array)
						{
							continue;
						}
						foreach (JsonElement item2 in value.EnumerateArray())
						{
							if (item2.ValueKind == JsonValueKind.String)
							{
								string text = Norm(item2.GetString());
								if (text != null && text.Length > 0)
								{
									hashSet.Add(text);
								}
							}
						}
					}
					return hashSet;
				}
			}
		}
		return hashSet;
	}

	private static List<string> Paths(JsonElement? ships, string[] notOptimizationKeys)
	{
		List<string> list = new List<string>();
		if (ships.HasValue)
		{
			JsonElement valueOrDefault = ships.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Object)
			{
				if (!valueOrDefault.TryGetProperty("optimization", out var value) || value.ValueKind != JsonValueKind.Array)
				{
					return list;
				}
				HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				foreach (string propertyName in notOptimizationKeys)
				{
					if (!valueOrDefault.TryGetProperty(propertyName, out var value2) || value2.ValueKind != JsonValueKind.Array)
					{
						continue;
					}
					foreach (JsonElement item in value2.EnumerateArray())
					{
						if (item.ValueKind == JsonValueKind.String)
						{
							hashSet.Add(Norm(item.GetString()));
						}
					}
				}
				{
					foreach (JsonElement item2 in value.EnumerateArray())
					{
						if (item2.ValueKind == JsonValueKind.String)
						{
							string text = Norm(item2.GetString());
							if (text.Length > 0 && !hashSet.Contains(text) && !list.Contains(text))
							{
								list.Add(text);
							}
						}
					}
					return list;
				}
			}
		}
		return list;
	}

	public static string Norm(string? value)
	{
		string text = (value ?? string.Empty).Trim().Replace('\\', '/');
		if (text.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring("update:/".Length);
		}
		text = text.Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase);
		return text.Trim('/').ToLowerInvariant();
	}

	public static bool IsLive(XDocument doc, IReadOnlyCollection<string> paths)
	{
		HashSet<string> set = ToSet(paths);
		return doc.Root?.Element("dataFiles")?.Elements("Item").Any((XElement it) => set.Contains(Norm(it.Element("filename")?.Value))) == true;
	}

	public static int Disable(XDocument doc, IReadOnlyCollection<string> paths)
	{
		XElement root = doc.Root;
		if (root == null || paths.Count == 0)
		{
			return 0;
		}
		OptCoreShadow.TapEdit("off", paths);
		HashSet<string> hashSet = ToSet(paths);
		int num = 0;
		foreach (XElement item in root.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
		{
			if (hashSet.Contains(Norm(item.Element("filename")?.Value)))
			{
				item.ReplaceWith(ToComment(item));
				num++;
			}
		}
		foreach (XElement item2 in root.Descendants("filesToEnable").ToList())
		{
			foreach (XElement item3 in item2.Elements("Item").ToList())
			{
				if (hashSet.Contains(Norm(item3.Value)))
				{
					item3.ReplaceWith(ToComment(item3));
					num++;
				}
			}
		}
		return num;
	}

	public static int Enable(XDocument doc, IReadOnlyCollection<string> paths)
	{
		XElement root = doc.Root;
		if (root == null || paths.Count == 0)
		{
			return 0;
		}
		OptCoreShadow.TapEdit("on", paths);
		HashSet<string> hashSet = ToSet(paths);
		int num = 0;
		foreach (XComment item in root.DescendantNodes().OfType<XComment>().ToList())
		{
			XElement xElement = FromComment(item);
			if (xElement == null)
			{
				continue;
			}
			string value;
			if (xElement.Name.LocalName == "Item")
			{
				XElement xElement2 = xElement.Element("filename");
				if (xElement2 != null)
				{
					value = xElement2.Value;
					goto IL_00a8;
				}
			}
			value = xElement.Value;
			goto IL_00a8;
			IL_00a8:
			string value2 = value;
			if (hashSet.Contains(Norm(value2)))
			{
				item.ReplaceWith(xElement);
				num++;
			}
		}
		foreach (string p in hashSet.Where((string text) => !IsLive(doc, new string[1] { text })))
		{
			XElement xElement3 = root.Element("dataFiles");
			if (xElement3 == null)
			{
				xElement3 = new XElement("dataFiles");
				root.AddFirst(xElement3);
			}
			xElement3.Add(new XElement("Item", new XElement("filename", "update:/" + p), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true"))));
			num++;
			if (!root.Descendants("filesToEnable").SelectMany((XElement f) => f.Elements("Item")).Any((XElement i) => Norm(i.Value) == p))
			{
				FindTargetFilesToEnable(root).Add(new XElement("Item", "update:/" + p));
				num++;
			}
		}
		return num;
	}

	private static HashSet<string> ToSet(IEnumerable<string> paths)
	{
		return new HashSet<string>(from p in paths.Select(Norm)
			where p.Length > 0
			select p, StringComparer.OrdinalIgnoreCase);
	}

	private static XComment ToComment(XElement el)
	{
		return new XComment("miami-redux-opt-off:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(el.ToString(SaveOptions.DisableFormatting))));
	}

	private static XElement? FromComment(XComment c)
	{
		string text = c.Value.Trim();
		if (!text.StartsWith("miami-redux-opt-off:", StringComparison.Ordinal))
		{
			return null;
		}
		try
		{
			return XElement.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(text.Substring("miami-redux-opt-off:".Length))));
		}
		catch
		{
			return null;
		}
	}

	private static XElement FindTargetFilesToEnable(XElement root)
	{
		XElement xElement = root.Element("contentChangeSets");
		if (xElement == null)
		{
			xElement = new XElement("contentChangeSets");
			root.Add(xElement);
		}
		List<XElement> source = xElement.Elements("Item").ToList();
		XElement xElement2 = source.FirstOrDefault((XElement i) => string.Equals(i.Element("changeSetName")?.Value?.Trim(), "CCS_TITLE_UPDATE_STREAMING", StringComparison.OrdinalIgnoreCase)) ?? (from i in source
			where i.Element("executionConditions") == null
			orderby i.Element("filesToEnable")?.Elements("Item").Count() ?? 0 descending
			select i).FirstOrDefault();
		if (xElement2 == null)
		{
			xElement2 = new XElement("Item", new XElement("changeSetName", "CCS_TITLE_UPDATE_STREAMING"));
			xElement.Add(xElement2);
		}
		XElement xElement3 = xElement2.Element("filesToEnable");
		if (xElement3 == null)
		{
			xElement3 = new XElement("filesToEnable");
			xElement2.Add(xElement3);
		}
		return xElement3;
	}
}
