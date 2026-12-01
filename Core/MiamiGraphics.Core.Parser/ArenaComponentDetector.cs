using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Parser;

public static class ArenaComponentDetector
{
	private static readonly string[] ArenaMarkers = new string[5] { "sp1_10_brand_01_wip_dontdelq.ydr", "sp1_10_details5.ydr", "v_62_bannersx.ydr", "v_62_blinds.ydr", "sp1_10_ground_2.ydr" };

	private static bool IsNewArenaFile(string name)
	{
		if (!name.StartsWith("mj_ma_", StringComparison.OrdinalIgnoreCase))
		{
			return name.StartsWith("mazearena_", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static ComponentInfo Detect(IArchiveDirectory moddedRoot, ContentXmlInfo contentInfo)
	{
		ComponentInfo componentInfo = new ComponentInfo
		{
			Flags = new List<string> { "transferable" }
		};
		if (contentInfo == null || contentInfo.CustomRpfs == null || contentInfo.CustomRpfs.Count == 0)
		{
			return componentInfo;
		}
		List<string> list = new List<string>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string customRpf in contentInfo.CustomRpfs)
		{
			string text = StripUpdatePrefix(customRpf);
			if (!TryOpenNestedArchive(moddedRoot, text, out IArchive archive))
			{
				Console.WriteLine("[ArenaDetector] Пропуск кандидата " + customRpf + ": не удалось открыть внутри update.rpf.");
				continue;
			}
			using (archive)
			{
				HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				CollectMarkersRecursive(archive.Root, hashSet2);
				if (hashSet2.Count <= 0)
				{
					continue;
				}
				list.Add(text);
				foreach (string item in hashSet2)
				{
					hashSet.Add(item);
				}
				Console.WriteLine($"[ArenaDetector] {text} - арена (маркеры: {string.Join(", ", hashSet2)}).");
			}
		}
		if (list.Count == 0)
		{
			return componentInfo;
		}
		componentInfo.IsFound = true;
		componentInfo.InternalPaths = (from x in list.Distinct(StringComparer.OrdinalIgnoreCase)
			orderby x
			select x).ToList();
		componentInfo.SourceRpf = componentInfo.InternalPaths[0];
		foreach (string item2 in hashSet.OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
		{
			componentInfo.Flags.Add("marker:" + item2);
		}
		return componentInfo;
	}

	private static string StripUpdatePrefix(string path)
	{
		string text = (path ?? "").Replace('\\', '/').Trim();
		if (text.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring("update:/".Length);
		}
		return text.TrimStart('/');
	}

	private static bool TryOpenNestedArchive(IArchiveDirectory root, string rpfInternalPath, out IArchive? archive)
	{
		archive = null;
		if (string.IsNullOrWhiteSpace(rpfInternalPath))
		{
			return false;
		}
		string[] parts = rpfInternalPath.Split(new char[1] { '/' }, StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length == 0)
		{
			return false;
		}
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			archiveDirectory = archiveDirectory?.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return false;
			}
		}
		if (!(archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
		{
			return false;
		}
		try
		{
			Stream stream = archiveBinaryFile.GetStream();
			archive = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static void CollectMarkersRecursive(IArchiveDirectory dir, HashSet<string> found)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			string[] arenaMarkers = ArenaMarkers;
			foreach (string text in arenaMarkers)
			{
				if (archiveFile.Name.Equals(text, StringComparison.OrdinalIgnoreCase))
				{
					found.Add(text);
					break;
				}
			}
			if (IsNewArenaFile(archiveFile.Name))
			{
				found.Add(archiveFile.Name.StartsWith("mazearena_", StringComparison.OrdinalIgnoreCase) ? "mazearena_*" : "mj_ma_*");
			}
			if (!archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(archiveFile is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			try
			{
				using Stream stream = archiveBinaryFile.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				CollectMarkersRecursive(rageArchiveWrapper.Root, found);
			}
			catch
			{
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			CollectMarkersRecursive(directories[i], found);
		}
	}
}
