using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.System;

public static class MajesticPacks
{
	private static readonly Regex MountLine = new Regex("Mounting resource (([a-z0-9]+(?:_[a-z0-9]+)*?)_pack_([a-z0-9]+)(?:_[a-z0-9_]+)?)\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex ClientModLine = new Regex("Client mod\\s+.*?[\\\\/]mods[\\\\/]resources[\\\\/][^\\\\/]+[\\\\/]([^\\\\/]+?)\\.mjmd\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Dictionary<string, string> CatalogAuthors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["fl"] = "Logan Fletcher",
		["majestic"] = "Majestic"
	};

	private const int MaxLines = 3000;

	public static IReadOnlyList<MajesticPack> Detect()
	{
		return Detect(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "majestic-launcher", "Multiplayer", "logs"));
	}

	public static IReadOnlyList<MajesticPack> Detect(string logsDir)
	{
		try
		{
			if (!Directory.Exists(logsDir))
			{
				return Array.Empty<MajesticPack>();
			}
			FileInfo fileInfo = (from f in new DirectoryInfo(logsDir).GetFiles("client_*.log")
				orderby f.LastWriteTimeUtc descending
				select f).FirstOrDefault();
			if (fileInfo == null)
			{
				return Array.Empty<MajesticPack>();
			}
			using FileStream stream = new FileStream(fileInfo.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			using StreamReader streamReader = new StreamReader(stream);
			List<string> list = new List<string>();
			for (int num = 0; num < 3000; num++)
			{
				string text = streamReader.ReadLine();
				if (text == null)
				{
					break;
				}
				list.Add(text);
			}
			return Parse(list);
		}
		catch
		{
			return Array.Empty<MajesticPack>();
		}
	}

	internal static IReadOnlyList<MajesticPack> Parse(IEnumerable<string> lines)
	{
		List<MajesticPack> list = new List<MajesticPack>();
		foreach (string line in lines)
		{
			Match match = MountLine.Match(line);
			if (match.Success)
			{
				string name = match.Groups[1].Value;
				if (!list.Any((MajesticPack p) => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
				{
					list.Add(new MajesticPack(name, match.Groups[3].Value.ToLowerInvariant(), match.Groups[2].Value.ToLowerInvariant()));
				}
				continue;
			}
			Match match2 = ClientModLine.Match(line);
			if (!match2.Success)
			{
				continue;
			}
			string mod = match2.Groups[1].Value;
			if (list.Any((MajesticPack p) => p.Name.Equals(mod, StringComparison.OrdinalIgnoreCase)))
			{
				continue;
			}
			string author = CatalogAuthor(mod);
			IReadOnlyList<string> readOnlyList = CatalogKinds(mod);
			if (readOnlyList.Count == 0)
			{
				list.Add(new MajesticPack(mod, "other", author, Catalog: true));
				continue;
			}
			list.AddRange(readOnlyList.Select((string k) => new MajesticPack(mod, k, author, Catalog: true)));
		}
		return list;
	}

	internal static IReadOnlyList<string> CatalogKinds(string name)
	{
		string text = name.ToLowerInvariant();
		string[] source = text.Split(new char[4] { '_', '-', '.', ' ' }, StringSplitOptions.RemoveEmptyEntries);
		List<string> list = new List<string>();
		if (text.Contains("minimap"))
		{
			list.Add("minimap");
			list.Add("bigmap");
		}
		else if (text.Contains("bigmap") || text.Contains("pausemap") || source.Any((string w) => w.EndsWith("map", StringComparison.Ordinal)))
		{
			list.Add("bigmap");
		}
		if (text.Contains("timecyc") || Enumerable.Contains(source, "tc"))
		{
			list.Add("timecycle");
		}
		if (text.Contains("crosshair") || text.Contains("reticle"))
		{
			list.Add("crosshair");
		}
		return list;
	}

	internal static string CatalogAuthor(string name)
	{
		string key = name.Split('_')[0];
		if (!CatalogAuthors.TryGetValue(key, out string value))
		{
			return "";
		}
		return value;
	}

	public static string Label(MajesticPack p)
	{
		if (p.Catalog)
		{
			if (p.Owner.Length <= 0)
			{
				return p.Name;
			}
			return p.Name + " (" + p.Owner + ")";
		}
		return string.Join(" ", from w in p.Owner.Split('_', StringSplitOptions.RemoveEmptyEntries)
			select char.ToUpperInvariant(w[0]) + w.Substring(1));
	}
}
