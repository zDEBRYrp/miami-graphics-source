using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingReduxPlaceArchive
{
	public sealed record Want(string Loc, IReadOnlyList<string>? Archives, Func<string, string?>? Why = null, bool Scan = false);

	public sealed class Plan
	{
		public List<(string Path, string Loc)> Disable { get; } = new List<(string, string)>();

		public List<(string Path, string Loc)> Enable { get; } = new List<(string, string)>();

		public List<string> Notes { get; } = new List<string>();

		public bool HasChanges
		{
			get
			{
				if (Disable.Count <= 0)
				{
					return Enable.Count > 0;
				}
				return true;
			}
		}
	}

	public const string Marker = "miami-mapping-place-off:";

	private static readonly Regex AreaRx = new Regex("^(?:[a-z]{2,4}_)?([a-z]{2,3}\\d_\\d{2})(?:_|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex DlcPrefixRx = new Regex("^[a-z]{2,4}_(?=[a-z]{2,3}\\d_\\d{2}(?:_|$))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly HashSet<string> MapExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".ydr", ".yft", ".ytd", ".ybn", ".ymap", ".ytyp", ".ydd" };

	private static readonly string[] GameRoots = new string[11]
	{
		"x64/levels/", "x64/models/", "x64/data/", "x64/patch/", "x64/textures/", "x64/anim/", "x64/audio/", "x64/movies/", "x64/dlcpacks/", "dlc_patch/",
		"common/"
	};

	public const int StubBytes = 256;

	public static bool Replaces(string kind, string? placeReduxId, string? installedReduxId)
	{
		if ((!(kind == "work") && !(kind == "vanilla")) || 1 == 0)
		{
			if (kind == "redux" && !string.IsNullOrWhiteSpace(installedReduxId))
			{
				return !string.Equals(placeReduxId, installedReduxId, StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
		return true;
	}

	public static List<string> Candidates(MappingLocation loc, JsonElement? ships, List<string>? notes = null)
	{
		return Candidates(loc.ShipKey, ships, notes);
	}

	public static List<string> Candidates(string shipKey, JsonElement? ships, List<string>? notes = null)
	{
		List<string> list = new List<string>();
		if (ships.HasValue)
		{
			JsonElement valueOrDefault = ships.GetValueOrDefault();
			if (valueOrDefault.ValueKind == JsonValueKind.Object)
			{
				if (!valueOrDefault.TryGetProperty(shipKey, out var value) || value.ValueKind != JsonValueKind.Array)
				{
					return list;
				}
				Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				foreach (JsonProperty item in valueOrDefault.EnumerateObject())
				{
					if (item.Name.Equals(shipKey, StringComparison.OrdinalIgnoreCase) || item.Value.ValueKind != JsonValueKind.Array)
					{
						continue;
					}
					foreach (JsonElement item2 in item.Value.EnumerateArray())
					{
						if (item2.ValueKind == JsonValueKind.String)
						{
							string text = ReduxOptService.Norm(item2.GetString());
							if (text != null && text.Length > 0)
							{
								dictionary.TryAdd(text, item.Name);
							}
						}
					}
				}
				{
					foreach (JsonElement item3 in value.EnumerateArray())
					{
						if (item3.ValueKind != JsonValueKind.String)
						{
							continue;
						}
						string text2 = ReduxOptService.Norm(item3.GetString());
						if (text2 != null && text2.Length > 0 && !list.Contains(text2))
						{
							if (dictionary.TryGetValue(text2, out var value2))
							{
								notes?.Add(text2 + ": везёт ещё и " + value2 + " - не трогаем");
							}
							else
							{
								list.Add(text2);
							}
						}
					}
					return list;
				}
			}
		}
		return list;
	}

	public static IReadOnlyList<string> Areas(MappingLocation loc)
	{
		return (from c in loc.Core
			select AreaRx.Match(c) into m
			where m.Success
			select m.Groups[1].Value.ToLowerInvariant()).Distinct().ToList();
	}

	public static string? ForeignFile(MappingLocation loc, IEnumerable<string> names)
	{
		return ForeignFile(names, Rule(loc));
	}

	public static string? ForeignFile(IEnumerable<string> names, Func<string, string?> why)
	{
		int num = 0;
		foreach (string name in names)
		{
			num++;
			string text = why(Path.GetFileName(name.Replace('\\', '/')).ToLowerInvariant());
			if (text != null)
			{
				return text;
			}
		}
		if (num != 0)
		{
			return null;
		}
		return "архив пуст";
	}

	public static Func<string, string?> Rule(MappingLocation loc)
	{
		IReadOnlyList<string> areas = Areas(loc);
		List<MappingLocation> others = MappingLocations.Others(loc).ToList();
		return (string leaf) =>
		{
			if (leaf == "_manifest.ymf")
			{
				return (string?)null;
			}
			if (!MapExts.Contains(Path.GetExtension(leaf)))
			{
				return leaf + " - не файл карты";
			}
			if (loc.IsSignature(leaf))
			{
				return (string?)null;
			}
			MappingLocation mappingLocation = others.FirstOrDefault((MappingLocation x) => x.IsSignature(leaf));
			if (mappingLocation != null)
			{
				return leaf + " - файл места " + mappingLocation.Id;
			}
			var (value, text) = Stems(leaf);
			if (loc.Core.Contains(value, StringComparer.OrdinalIgnoreCase) || loc.Core.Contains(text, StringComparer.OrdinalIgnoreCase))
			{
				return (string?)null;
			}
			if (InAreas(text, areas))
			{
				return (string?)null;
			}
			return (text.StartsWith("prop_", StringComparison.Ordinal) || text.Contains("_prop_", StringComparison.Ordinal)) ? null : (leaf + " - не из места");
		};
	}

	public static Func<string, string?> DlcRule(IEnumerable<string> dlcNames)
	{
		HashSet<string> set = new HashSet<string>(dlcNames.Select((string n) => Path.GetFileName(n.Replace('\\', '/')).ToLowerInvariant()), StringComparer.OrdinalIgnoreCase);
		List<string> areas = (from n in set
			where MapExts.Contains(Path.GetExtension(n))
			select AreaRx.Match(Stems(n).Bare) into m
			where m.Success
			select m.Groups[1].Value.ToLowerInvariant()).Distinct().ToList();
		return (string leaf) =>
		{
			if (leaf == "_manifest.ymf" || set.Contains(leaf))
			{
				return (string?)null;
			}
			if (!MapExts.Contains(Path.GetExtension(leaf)))
			{
				return leaf + " - не файл карты";
			}
			return InAreas(Stems(leaf).Stem, areas) ? null : (leaf + " - нет в DLC места");
		};
	}

	private static bool InAreas(string stem, IReadOnlyCollection<string> areas)
	{
		return areas.Any((string a) => stem == a || stem.StartsWith(a + "_", StringComparison.Ordinal));
	}

	private static (string Bare, string Stem) Stems(string leaf)
	{
		string text = Path.GetFileNameWithoutExtension(leaf);
		int num = text.LastIndexOf('@');
		if (num >= 0)
		{
			string text2 = text;
			int num2 = num + 1;
			text = text2.Substring(num2, text2.Length - num2);
		}
		int num3 = text.IndexOf('+');
		if (num3 > 0)
		{
			text = text.Substring(0, num3);
		}
		return (Bare: text, Stem: DlcPrefixRx.Replace(text, ""));
	}

	public static HashSet<string>? ArchiveLeafNames(string rpfPath)
	{
		try
		{
			HashSet<string> res = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(rpfPath))
			{
				Walk(rageArchiveWrapper.Root, 0);
				return res;
			}
			void Walk(IArchiveDirectory dir, int depth)
			{
				IArchiveFile[] files = dir.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					res.Add(archiveFile.Name.ToLowerInvariant());
					if (depth < 3 && archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && archiveFile is IArchiveBinaryFile archiveBinaryFile)
					{
						try
						{
							using MemoryStream memoryStream = new MemoryStream();
							archiveBinaryFile.Export(memoryStream);
							memoryStream.Position = 0L;
							using RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Open(memoryStream, archiveFile.Name, leaveOpen: true);
							Walk(rageArchiveWrapper2.Root, depth + 1);
						}
						catch
						{
						}
					}
				}
				IArchiveDirectory[] directories = dir.GetDirectories();
				for (int i = 0; i < directories.Length; i++)
				{
					Walk(directories[i], depth);
				}
			}
		}
		catch
		{
			return null;
		}
	}

	public static bool IsGamePath(string path)
	{
		string p = ReduxOptService.Norm(path);
		return GameRoots.Any((string r) => p.StartsWith(r, StringComparison.Ordinal));
	}

	private static bool Under(string? rel, string path)
	{
		if (rel != null)
		{
			if (!rel.Equals(path, StringComparison.OrdinalIgnoreCase))
			{
				return rel.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}

	public static bool IsLive(XDocument doc, string path)
	{
		string p = ReduxOptService.Norm(path);
		return doc.Root?.Element("dataFiles")?.Elements("Item").Any((XElement it) => string.Equals(ZalazyService.UpdateRelPath(it.Element("filename")?.Value), p, StringComparison.OrdinalIgnoreCase)) == true;
	}

	public static Dictionary<string, string> Disabled(XDocument doc)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (XComment item in doc.DescendantNodes().OfType<XComment>())
		{
			(string, XElement)? tuple = FromComment(item);
			if (tuple.HasValue)
			{
				(string, XElement) valueOrDefault = tuple.GetValueOrDefault();
				string text = ZalazyService.UpdateRelPath(PathOf(valueOrDefault.Item2));
				if (text != null)
				{
					dictionary.TryAdd(text, valueOrDefault.Item1);
				}
			}
		}
		return dictionary;
	}

	public static HashSet<string> DisabledPaths(byte[]? contentXml)
	{
		if (contentXml == null)
		{
			return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		}
		try
		{
			return Disabled(XDocument.Parse(ZalazyService.DecodeText(contentXml))).Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
		}
		catch
		{
			return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		}
	}

	public static int Disable(XDocument doc, string path, string loc)
	{
		XElement root = doc.Root;
		if (root == null)
		{
			return 0;
		}
		string path2 = ReduxOptService.Norm(path);
		int num = 0;
		foreach (XElement item in root.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
		{
			if (Under(ZalazyService.UpdateRelPath(item.Element("filename")?.Value), path2))
			{
				item.ReplaceWith(ToComment(item, loc));
				num++;
			}
		}
		foreach (XElement item2 in root.Descendants("filesToEnable").ToList())
		{
			foreach (XElement item3 in item2.Elements("Item").ToList())
			{
				if (Under(ZalazyService.UpdateRelPath(item3.Value), path2))
				{
					item3.ReplaceWith(ToComment(item3, loc));
					num++;
				}
			}
		}
		return num;
	}

	public static int Enable(XDocument doc, string path)
	{
		string path2 = ReduxOptService.Norm(path);
		int num = 0;
		foreach (XComment item in doc.DescendantNodes().OfType<XComment>().ToList())
		{
			(string, XElement)? tuple = FromComment(item);
			if (tuple.HasValue)
			{
				(string, XElement) valueOrDefault = tuple.GetValueOrDefault();
				if (Under(ZalazyService.UpdateRelPath(PathOf(valueOrDefault.Item2)), path2))
				{
					item.ReplaceWith(valueOrDefault.Item2);
					num++;
				}
			}
		}
		return num;
	}

	private static string? PathOf(XElement el)
	{
		XElement xElement = el.Element("filename");
		if (xElement == null)
		{
			return el.Value;
		}
		return xElement.Value;
	}

	private static XComment ToComment(XElement el, string loc)
	{
		return new XComment("miami-mapping-place-off:" + loc + ":" + Convert.ToBase64String(Encoding.UTF8.GetBytes(el.ToString(SaveOptions.DisableFormatting))));
	}

	private static (string Loc, XElement El)? FromComment(XComment c)
	{
		string text = c.Value.Trim();
		if (!text.StartsWith("miami-mapping-place-off:", StringComparison.Ordinal))
		{
			return null;
		}
		string text2 = text;
		int length = "miami-mapping-place-off:".Length;
		string text3 = text2.Substring(length, text2.Length - length);
		int num = text3.IndexOf(':');
		if (num <= 0)
		{
			return null;
		}
		try
		{
			string item = text3.Substring(0, num);
			Encoding uTF = Encoding.UTF8;
			text2 = text3;
			length = num + 1;
			return (item, XElement.Parse(uTF.GetString(Convert.FromBase64String(text2.Substring(length, text2.Length - length)))));
		}
		catch
		{
			return null;
		}
	}

	public static Plan Prepare(XDocument doc, IReadOnlyList<Want> wants, Func<string, IReadOnlyList<string>?> namesOf, Func<string, bool>? owns = null)
	{
		Plan plan = new Plan();
		Dictionary<string, string> dictionary = (from kv in Disabled(doc)
			where kv.Key.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && !kv.Key.Contains(".rpf/", StringComparison.OrdinalIgnoreCase) && (owns == null || owns(kv.Value))
			select kv).ToDictionary((KeyValuePair<string, string> kv) => kv.Key, (KeyValuePair<string, string> kv) => kv.Value, StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, IReadOnlyList<string>?> names = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
		List<string> list = (wants.Any((Want want) => want.Scan) ? LiveOverlays(doc) : new List<string>());
		foreach (Want w in wants)
		{
			if (w.Archives == null && !w.Scan)
			{
				continue;
			}
			object obj = w.Why;
			if (obj == null)
			{
				MappingLocation mappingLocation = MappingLocations.ById(w.Loc);
				obj = ((mappingLocation != null) ? Rule(mappingLocation) : null);
			}
			Func<string, string?> rule = (Func<string, string?>)obj;
			if (rule == null)
			{
				continue;
			}
			List<string> list2 = (from a in (w.Archives ?? Array.Empty<string>()).Select(ReduxOptService.Norm)
				where a.Length > 0
				select a).ToList();
			IEnumerable<string> second = from kv in dictionary
				where kv.Value.Equals(w.Loc, StringComparison.OrdinalIgnoreCase)
				select kv.Key;
			IEnumerable<string> second2;
			if (!w.Scan)
			{
				second2 = Enumerable.Empty<string>();
			}
			else
			{
				IEnumerable<string> enumerable = list;
				second2 = enumerable;
			}
			foreach (string item in list2.Concat(second2).Concat(second).Distinct(StringComparer.OrdinalIgnoreCase)
				.ToList())
			{
				bool flag = list2.Contains(item, StringComparer.OrdinalIgnoreCase);
				if (hashSet.Contains(item))
				{
					continue;
				}
				if (dictionary.ContainsKey(item))
				{
					hashSet.Add(item);
					continue;
				}
				if (IsGamePath(item))
				{
					if (flag)
					{
						plan.Notes.Add(w.Loc + ": " + item + " - путь игры, с прописи не снять");
					}
					continue;
				}
				if (!IsLive(doc, item))
				{
					if (flag)
					{
						plan.Notes.Add(w.Loc + ": " + item + " - не прописан в content.xml");
					}
					continue;
				}
				IReadOnlyList<string> readOnlyList = NamesOf(item);
				if (readOnlyList == null)
				{
					if (flag)
					{
						plan.Notes.Add(w.Loc + ": " + item + " - архив не прочитан, не снят");
					}
					continue;
				}
				string text = ForeignFile(readOnlyList, rule);
				if (text != null)
				{
					if (flag || readOnlyList.Select((string f) => Path.GetFileName(f).ToLowerInvariant()).Any((string f) => f != "_manifest.ymf" && rule(f) == null))
					{
						plan.Notes.Add($"{w.Loc}: {item} не снят - {text}");
					}
				}
				else
				{
					plan.Disable.Add((item, w.Loc));
					hashSet.Add(item);
				}
			}
		}
		HashSet<string> hashSet2 = (from want in wants
			where want.Archives == null && !want.Scan
			select want.Loc).ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (var (text4, text5) in dictionary)
		{
			if (!hashSet.Contains(text4))
			{
				if (hashSet2.Contains(text5))
				{
					plan.Notes.Add(text5 + ": ships редукса не узнать - " + text4 + " остаётся снятым");
				}
				else
				{
					plan.Enable.Add((text4, text5));
				}
			}
		}
		return plan;
		IReadOnlyList<string>? NamesOf(string a)
		{
			if (!names.TryGetValue(a, out IReadOnlyList<string> value))
			{
				return names[a] = namesOf(a);
			}
			return value;
		}
	}

	public static List<string> LiveOverlays(XDocument doc)
	{
		return (from it in doc.Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>()
			select ZalazyService.UpdateRelPath(it.Element("filename")?.Value) into rel
			where rel != null && rel.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && !rel.Contains(".rpf/", StringComparison.OrdinalIgnoreCase) && !rel.StartsWith("miami_", StringComparison.OrdinalIgnoreCase) && !IsGamePath(rel) && !OverlayModDetector.IsOwnPath(rel)
			select (rel)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static Plan Prepare(IArchiveDirectory root, IReadOnlyList<Want> wants, Func<string, bool>? owns = null)
	{
		IArchiveFile entry;
		return Prepare(ReadContent(root, out entry) ?? throw new InvalidOperationException("content.xml не прочитан"), wants, (string p) => NamesOf(root, p), owns);
	}

	public static bool Commit(IArchiveDirectory root, Plan plan)
	{
		if (!plan.HasChanges)
		{
			return false;
		}
		XDocument xDocument = ReadContent(root, out IArchiveFile entry);
		if (xDocument == null || !(entry is IArchiveBinaryFile archiveBinaryFile))
		{
			return false;
		}
		int num = 0;
		foreach (var item4 in plan.Disable)
		{
			string item = item4.Path;
			string item2 = item4.Loc;
			num += Disable(xDocument, item, item2);
		}
		foreach (var item5 in plan.Enable)
		{
			string item3 = item5.Path;
			num += Enable(xDocument, item3);
		}
		if (num == 0)
		{
			return false;
		}
		byte[] array = ZalazyService.SerializeXml(xDocument);
		archiveBinaryFile.Import(new MemoryStream(array));
		archiveBinaryFile.IsCompressed = false;
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.UncompressedSize = (uint)array.Length;
		return true;
	}

	private static XDocument? ReadContent(IArchiveDirectory root, out IArchiveFile? entry)
	{
		entry = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (entry != null)
		{
			return XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(entry)));
		}
		return null;
	}

	public static List<string>? NamesOf(IArchiveDirectory root, string path)
	{
		try
		{
			string[] parts = ReduxOptService.Norm(path).Split('/');
			IArchiveDirectory archiveDirectory = root;
			int i;
			for (i = 0; i < parts.Length - 1; i++)
			{
				if (archiveDirectory == null)
				{
					break;
				}
				archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory x) => x.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			}
			if (!(archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
			{
				return null;
			}
			List<string> res;
			using (Stream stream = archiveBinaryFile.GetStream())
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				res = new List<string>();
				Walk(rageArchiveWrapper.Root, "");
				return res;
			}
			void Walk(IArchiveDirectory dir, string prefix)
			{
				IArchiveFile[] files = dir.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					if (archiveFile.Size >= 256)
					{
						res.Add(prefix + archiveFile.Name);
					}
				}
				IArchiveDirectory[] directories = dir.GetDirectories();
				foreach (IArchiveDirectory archiveDirectory2 in directories)
				{
					Walk(archiveDirectory2, prefix + archiveDirectory2.Name + "/");
				}
			}
		}
		catch
		{
			return null;
		}
	}
}
