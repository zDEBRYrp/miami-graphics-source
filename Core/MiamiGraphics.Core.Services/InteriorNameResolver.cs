using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class InteriorNameResolver
{
	public static IReadOnlyDictionary<uint, string> Resolve(string gtaRoot, IReadOnlyCollection<uint> hashes, string? cachePath = null)
	{
		Dictionary<uint, string> known = LoadCache(cachePath);
		HashSet<uint> hashSet = new HashSet<uint>(hashes.Where((uint h) => !known.ContainsKey(h)));
		if (hashSet.Count == 0)
		{
			return known;
		}
		Dictionary<uint, string> dictionary = new Dictionary<uint, string>();
		foreach (string item in Directory.EnumerateFiles(gtaRoot, "x64*.rpf").OrderBy((string p) => p, StringComparer.OrdinalIgnoreCase))
		{
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(item);
				Walk(rageArchiveWrapper.Root, hashSet, dictionary, 2);
			}
			catch
			{
			}
			if (dictionary.Count == hashSet.Count)
			{
				break;
			}
		}
		if (dictionary.Count > 0)
		{
			foreach (var (key, value) in dictionary)
			{
				known[key] = value;
			}
			SaveCache(cachePath, known);
		}
		return known;
	}

	private static void Walk(IArchiveDirectory dir, HashSet<uint> need, Dictionary<uint, string> found, int depth)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(archiveFile.Name);
			if (fileNameWithoutExtension.Length > 0)
			{
				string text = fileNameWithoutExtension.ToLowerInvariant();
				uint num = JenkHash.GenHash(text);
				if (need.Contains(num) && !found.ContainsKey(num))
				{
					found[num] = text;
				}
			}
			if (depth <= 0 || !archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			using RageArchiveWrapper7 rageArchiveWrapper = InteriorVanillaSource.OpenNested(archiveFile);
			if (rageArchiveWrapper != null)
			{
				try
				{
					Walk(rageArchiveWrapper.Root, need, found, depth - 1);
				}
				catch
				{
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			Walk(directories[i], need, found, depth);
		}
	}

	private static Dictionary<uint, string> LoadCache(string? path)
	{
		Dictionary<uint, string> dictionary = new Dictionary<uint, string>();
		if (path == null || !File.Exists(path))
		{
			return dictionary;
		}
		try
		{
			foreach (string item in File.ReadLines(path))
			{
				int num = item.IndexOf(' ');
				if (num > 0 && uint.TryParse(item.AsSpan(0, num), out var result))
				{
					uint key = result;
					string text = item;
					int num2 = num + 1;
					dictionary[key] = text.Substring(num2, text.Length - num2);
				}
			}
		}
		catch
		{
			dictionary.Clear();
		}
		return dictionary;
	}

	private static void SaveCache(string? path, Dictionary<uint, string> map)
	{
		if (path == null)
		{
			return;
		}
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			string text = path + ".tmp";
			File.WriteAllLines(text, map.Select((KeyValuePair<uint, string> kv) => kv.Key + " " + kv.Value));
			File.Move(text, path, overwrite: true);
		}
		catch
		{
		}
	}
}
