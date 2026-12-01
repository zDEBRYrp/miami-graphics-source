using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.System;

public static class MajesticPacks
{
	private static readonly Regex MountLine = new Regex("Mounting resource (([a-z0-9]+(?:_[a-z0-9]+)*?)_pack_([a-z0-9]+)(?:_[a-z0-9_]+)?)\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private const int MaxLines = 3000;

	public static IReadOnlyList<MajesticPack> Detect()
	{
		return Detect(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "majestic-launcher", "Multiplayer", "logs"));
	}

	internal static IReadOnlyList<MajesticPack> Detect(string logsDir)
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
			}
		}
		return list;
	}
}
