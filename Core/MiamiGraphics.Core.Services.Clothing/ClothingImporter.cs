using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Clothing;

public static class ClothingImporter
{
	private static readonly Regex YddRe = new Regex("^((?:p_)?[a-z]+)_(\\d{3})(?:_([a-z]))?\\.ydd$", RegexOptions.IgnoreCase);

	private static readonly Regex YtdRe = new Regex("^((?:p_)?[a-z]+)_diff_(\\d{3})_([a-z])(?:_[a-z]+)?\\.ytd$", RegexOptions.IgnoreCase);

	private const int MaxArchiveDepth = 4;

	private const long MaxFileBytes = 67108864L;

	public static List<ImportedClothing> Import(IEnumerable<string> paths)
	{
		Dictionary<string, ImportedClothing> dictionary = new Dictionary<string, ImportedClothing>(StringComparer.OrdinalIgnoreCase);
		foreach (string path in paths)
		{
			if (!File.Exists(path))
			{
				continue;
			}
			if (Path.GetExtension(path).ToLowerInvariant() == ".zip")
			{
				using ZipArchive zipArchive = ZipFile.OpenRead(path);
				foreach (ZipArchiveEntry entry in zipArchive.Entries)
				{
					if (entry.Length == 0L || entry.Length > 2147483648u)
					{
						continue;
					}
					using Stream stream = entry.Open();
					using MemoryStream memoryStream = new MemoryStream();
					stream.CopyTo(memoryStream);
					AddBlob(dictionary, entry.FullName.Replace('\\', '/'), memoryStream.ToArray());
				}
			}
			else
			{
				AddBlob(dictionary, Path.GetFileName(path), File.ReadAllBytes(path));
			}
		}
		return (from i in dictionary.Values
			where i.YddBytes != null || i.Textures.Count > 0
			orderby i.Folder, i.Kind, i.Index
			select i).ToList();
	}

	private static void AddBlob(Dictionary<string, ImportedClothing> byKey, string path, byte[] bytes)
	{
		string text = path.Split('/').Last();
		string folder = (path.Contains('/') ? path.Split('/')[^2] : "");
		if (text.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			try
			{
				using MemoryStream stream = new MemoryStream(bytes);
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, text);
				Walk(byKey, rageArchiveWrapper.Root, "", 0);
				return;
			}
			catch
			{
				return;
			}
		}
		AddFile(byKey, folder, text, bytes);
	}

	private static void Walk(Dictionary<string, ImportedClothing> byKey, IArchiveDirectory dir, string dirName, int depth)
	{
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			Walk(byKey, archiveDirectory, archiveDirectory.Name, depth);
		}
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				if (depth >= 4 || !(archiveFile is IArchiveBinaryFile archiveBinaryFile))
				{
					continue;
				}
				try
				{
					using MemoryStream memoryStream = new MemoryStream();
					archiveBinaryFile.Export(memoryStream);
					memoryStream.Position = 0L;
					using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(memoryStream, archiveFile.Name, leaveOpen: true);
					Walk(byKey, rageArchiveWrapper.Root, "", depth + 1);
				}
				catch
				{
				}
			}
			else if ((YddRe.IsMatch(archiveFile.Name) || YtdRe.IsMatch(archiveFile.Name)) && archiveFile.Size <= 67108864)
			{
				using MemoryStream memoryStream2 = new MemoryStream();
				archiveFile.Export(memoryStream2);
				AddFile(byKey, dirName, archiveFile.Name, memoryStream2.ToArray());
			}
		}
	}

	private static void AddFile(Dictionary<string, ImportedClothing> byKey, string folder, string name, byte[] bytes)
	{
		Match match = YddRe.Match(name);
		Match match2 = (match.Success ? null : YtdRe.Match(name));
		if (match.Success || (match2 != null && match2.Success))
		{
			string text = (match.Success ? match.Groups[1].Value : match2.Groups[1].Value).ToLowerInvariant();
			int num = int.Parse(match.Success ? match.Groups[2].Value : match2.Groups[2].Value);
			string key = $"{folder}/{text}_{num:000}";
			if (!byKey.TryGetValue(key, out ImportedClothing value))
			{
				ImportedClothing importedClothing = new ImportedClothing
				{
					Folder = folder,
					Kind = text,
					Index = num
				};
				value = importedClothing;
				byKey[key] = importedClothing;
			}
			if (match.Success)
			{
				value.Ydd = name;
				value.YddBytes = bytes;
			}
			else
			{
				value.Textures[match2.Groups[3].Value.ToLowerInvariant()] = (name, bytes);
			}
		}
	}
}
