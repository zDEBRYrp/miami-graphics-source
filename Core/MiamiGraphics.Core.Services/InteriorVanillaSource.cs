using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class InteriorVanillaSource
{
	private sealed class Entry
	{
		public string Archive { get; set; } = "";

		public string Stamp { get; set; } = "";

		public string Sha { get; set; } = "";
	}

	internal static int LastArchivesOpened;

	public static Dictionary<string, byte[]> Find(string gtaRoot, IEnumerable<string> names, string? cacheDir = null)
	{
		HashSet<string> hashSet = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
		Dictionary<string, byte[]> result = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		LastArchivesOpened = 0;
		if (hashSet.Count == 0)
		{
			return result;
		}
		Dictionary<string, Entry> index = LoadIndex(cacheDir);
		foreach (string item in hashSet)
		{
			byte[] array = TryCached(gtaRoot, cacheDir, index, item);
			if (array != null)
			{
				result[item] = array;
			}
		}
		if (result.Count == hashSet.Count)
		{
			return result;
		}
		string archivesStamp = ArchivesStamp(gtaRoot);
		HashSet<string> knownMissing = hashSet.Where((string n) => !result.ContainsKey(n) && index.TryGetValue(MissingKey(n), out Entry value) && value.Stamp == archivesStamp).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (result.Count + knownMissing.Count == hashSet.Count)
		{
			return result;
		}
		Thread currentThread = Thread.CurrentThread;
		ThreadPriority priority = currentThread.Priority;
		bool flag = false;
		bool flag2 = true;
		try
		{
			currentThread.Priority = ThreadPriority.BelowNormal;
			foreach (string item2 in BaseArchives(gtaRoot))
			{
				HashSet<string> hashSet2 = new HashSet<string>(hashSet.Where((string n) => !result.ContainsKey(n) && !knownMissing.Contains(n)), StringComparer.OrdinalIgnoreCase);
				if (hashSet2.Count == 0)
				{
					break;
				}
				Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
				try
				{
					LastArchivesOpened++;
					using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(item2);
					Walk(rageArchiveWrapper.Root, hashSet2, dictionary, 3);
				}
				catch
				{
					flag2 = false;
				}
				foreach (var (text2, array3) in dictionary)
				{
					result[text2] = array3;
					if (Store(cacheDir, index, text2, array3, item2))
					{
						flag = true;
					}
				}
			}
		}
		finally
		{
			currentThread.Priority = priority;
		}
		if (flag2 && cacheDir != null)
		{
			foreach (string item3 in hashSet.Where((string n) => !result.ContainsKey(n) && !knownMissing.Contains(n)))
			{
				index[MissingKey(item3)] = new Entry
				{
					Archive = "*",
					Stamp = archivesStamp
				};
				flag = true;
			}
		}
		if (flag)
		{
			SaveIndex(cacheDir, index);
		}
		return result;
	}

	private static string MissingKey(string name)
	{
		return "!missing:" + name;
	}

	private static string ArchivesStamp(string gtaRoot)
	{
		return string.Join(";", from p in BaseArchives(gtaRoot)
			select Path.GetFileName(p) + ":" + Stamp(p));
	}

	internal static IEnumerable<string> BaseArchives(string gtaRoot)
	{
		if (!Directory.Exists(gtaRoot))
		{
			return Array.Empty<string>();
		}
		return (from p in Directory.EnumerateFiles(gtaRoot, "x64*.rpf")
			orderby (!Path.GetFileName(p).Equals("x64h.rpf", StringComparison.OrdinalIgnoreCase)) ? 1 : 0
			select p).ThenBy((string p) => p, StringComparer.OrdinalIgnoreCase);
	}

	private static void Walk(IArchiveDirectory dir, HashSet<string> missing, Dictionary<string, byte[]> found, int depth)
	{
		if (found.Count == missing.Count)
		{
			return;
		}
		IArchiveFile[] files = dir.GetFiles();
		IArchiveFile[] array = files;
		foreach (IArchiveFile archiveFile in array)
		{
			if (missing.Contains(archiveFile.Name) && !found.ContainsKey(archiveFile.Name))
			{
				byte[] array2 = Read(archiveFile);
				if (array2 != null)
				{
					found[archiveFile.Name] = array2;
				}
			}
		}
		if (found.Count == missing.Count)
		{
			return;
		}
		if (depth > 0)
		{
			HashSet<string> stems = (from n in missing
				where !found.ContainsKey(n)
				select Path.GetFileNameWithoutExtension(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
			foreach (IArchiveFile item in (from f in files
				where f.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase)
				orderby (!stems.Contains(Path.GetFileNameWithoutExtension(f.Name))) ? 1 : 0
				select f).ToList())
			{
				if (found.Count == missing.Count)
				{
					return;
				}
				using RageArchiveWrapper7 rageArchiveWrapper = OpenNested(item);
				if (rageArchiveWrapper != null)
				{
					Walk(rageArchiveWrapper.Root, missing, found, depth - 1);
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory dir2 in directories)
		{
			if (found.Count == missing.Count)
			{
				break;
			}
			Walk(dir2, missing, found, depth);
		}
	}

	internal static RageArchiveWrapper7? OpenNested(IArchiveFile f)
	{
		try
		{
			if (f is IArchiveBinaryFile { IsCompressed: false, IsEncrypted: false } archiveBinaryFile)
			{
				return RageArchiveWrapper7.Open(archiveBinaryFile.GetStream(), f.Name, leaveOpen: true);
			}
		}
		catch
		{
		}
		try
		{
			byte[] array = Read(f);
			if (array == null)
			{
				return null;
			}
			return RageArchiveWrapper7.Open(new MemoryStream(array, writable: false), f.Name);
		}
		catch
		{
			return null;
		}
	}

	internal static byte[]? Read(IArchiveFile f)
	{
		try
		{
			using MemoryStream memoryStream = new MemoryStream();
			if (f is IArchiveBinaryFile archiveBinaryFile)
			{
				archiveBinaryFile.Export(memoryStream);
			}
			else
			{
				if (!(f is IArchiveResourceFile archiveResourceFile))
				{
					return null;
				}
				archiveResourceFile.Export(memoryStream);
			}
			return memoryStream.ToArray();
		}
		catch
		{
			return null;
		}
	}

	private static string Stamp(string path)
	{
		FileInfo fileInfo = new FileInfo(path);
		if (!fileInfo.Exists)
		{
			return "";
		}
		return $"{fileInfo.Length}-{fileInfo.LastWriteTimeUtc.Ticks}";
	}

	private static string ShaOf(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b));
	}

	private static string CacheFile(string cacheDir, string name)
	{
		return Path.Combine(cacheDir, Path.GetFileName(name));
	}

	private static byte[]? TryCached(string gtaRoot, string? cacheDir, Dictionary<string, Entry> index, string name)
	{
		if (cacheDir == null || !index.TryGetValue(name, out Entry value))
		{
			return null;
		}
		try
		{
			string path = Path.Combine(gtaRoot, value.Archive);
			if (!File.Exists(path) || Stamp(path) != value.Stamp)
			{
				return null;
			}
			string path2 = CacheFile(cacheDir, name);
			if (!File.Exists(path2))
			{
				return null;
			}
			byte[] array = File.ReadAllBytes(path2);
			return (ShaOf(array) == value.Sha) ? array : null;
		}
		catch
		{
			return null;
		}
	}

	private static bool Store(string? cacheDir, Dictionary<string, Entry> index, string name, byte[] bytes, string archive)
	{
		if (cacheDir == null)
		{
			return false;
		}
		try
		{
			Directory.CreateDirectory(cacheDir);
			File.WriteAllBytes(CacheFile(cacheDir, name), bytes);
			index[name] = new Entry
			{
				Archive = Path.GetFileName(archive),
				Stamp = Stamp(archive),
				Sha = ShaOf(bytes)
			};
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static Dictionary<string, Entry> LoadIndex(string? cacheDir)
	{
		Dictionary<string, Entry> dictionary = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
		if (cacheDir == null)
		{
			return dictionary;
		}
		try
		{
			string path = Path.Combine(cacheDir, "index.json");
			if (!File.Exists(path))
			{
				return dictionary;
			}
			Dictionary<string, Entry> dictionary2 = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(path));
			return (dictionary2 == null) ? dictionary : new Dictionary<string, Entry>(dictionary2, StringComparer.OrdinalIgnoreCase);
		}
		catch
		{
			return dictionary;
		}
	}

	private static void SaveIndex(string? cacheDir, Dictionary<string, Entry> index)
	{
		if (cacheDir == null)
		{
			return;
		}
		try
		{
			Directory.CreateDirectory(cacheDir);
			string text = Path.Combine(cacheDir, "index.json");
			File.WriteAllText(text + ".tmp", JsonSerializer.Serialize(index));
			File.Move(text + ".tmp", text, overwrite: true);
		}
		catch
		{
		}
	}
}
