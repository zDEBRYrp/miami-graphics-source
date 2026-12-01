using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.System;

public static class GtaCopyScanner
{
	public static readonly string[] SourcePriority = new string[6] { "steam", "epic", "rockstar", "majestic", "ragemp", "disk" };

	public static List<string> ParseSteamLibraries(string vdf)
	{
		List<string> list = new List<string>();
		if (string.IsNullOrEmpty(vdf))
		{
			return list;
		}
		foreach (Match item in Regex.Matches(vdf, "\"path\"\\s+\"([^\"]+)\""))
		{
			list.Add(item.Groups[1].Value.Replace("\\\\", "\\"));
		}
		return list;
	}

	public static string NormalizeKey(string path)
	{
		try
		{
			path = Path.GetFullPath(path);
		}
		catch
		{
		}
		return path.TrimEnd('\\', '/').ToUpperInvariant();
	}

	public static List<GtaCopy> Merge(IEnumerable<GtaCandidate> candidates)
	{
		List<string> list = new List<string>();
		Dictionary<string, (string, List<string>)> dictionary = new Dictionary<string, (string, List<string>)>(StringComparer.Ordinal);
		foreach (GtaCandidate candidate in candidates)
		{
			if (!string.IsNullOrWhiteSpace(candidate.Path))
			{
				string text = NormalizeKey(candidate.Path);
				if (!dictionary.TryGetValue(text, out var value))
				{
					value = (dictionary[text] = (candidate.Path, new List<string>()));
					list.Add(text);
				}
				if (!value.Item2.Contains(candidate.Source))
				{
					value.Item2.Add(candidate.Source);
				}
			}
		}
		List<GtaCopy> list2 = new List<GtaCopy>();
		foreach (string item2 in list)
		{
			(string, List<string>) tuple2 = dictionary[item2];
			string item = tuple2.Item1;
			List<string> list3 = tuple2.Item2.OrderBy((string s) => PriorityOf(s)).ToList();
			var (exeVersion, build) = ReadExeVersion(item);
			list2.Add(new GtaCopy(item, list3[0], list3, DetectEdition(item), exeVersion, build));
		}
		return list2;
	}

	private static int PriorityOf(string source)
	{
		int num = Array.IndexOf(SourcePriority, source);
		if (num >= 0)
		{
			return num;
		}
		return SourcePriority.Length;
	}

	public static string? DetectEdition(string path)
	{
		try
		{
			if (File.Exists(Path.Combine(path, "GTA5_Enhanced.exe")))
			{
				return "enhanced";
			}
		}
		catch
		{
		}
		if (path.IndexOf("Legacy", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return null;
		}
		return "legacy";
	}

	public static (string? Version, int? Build) ReadExeVersion(string path)
	{
		try
		{
			string text = Path.Combine(path, "GTA5.exe");
			if (!File.Exists(text))
			{
				return (Version: null, Build: null);
			}
			string? fileVersion = FileVersionInfo.GetVersionInfo(text).FileVersion;
			return (Version: fileVersion, Build: BuildOf(fileVersion));
		}
		catch
		{
			return (Version: null, Build: null);
		}
	}

	public static int? BuildOf(string? fileVersion)
	{
		if (string.IsNullOrWhiteSpace(fileVersion))
		{
			return null;
		}
		string[] array = fileVersion.Split('.');
		if (array.Length < 3 || !int.TryParse(array[2].Trim(), out var result) || result <= 0)
		{
			return null;
		}
		return result;
	}
}
