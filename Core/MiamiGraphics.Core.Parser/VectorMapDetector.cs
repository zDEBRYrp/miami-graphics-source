using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Services;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Parser;

public static class VectorMapDetector
{
	private sealed class ScannedHost
	{
		public string Path = "";

		public bool Readable = true;

		public List<string> Tiles = new List<string>();

		public long Bytes;

		public string Fingerprint = "";
	}

	private const int MaxDepth = 4;

	private static readonly string[] CompanionNames = new string[4] { "minimap_main_map.gfx", "int3232302352.gfx", "minimap.ymt", "mapzoomdata.meta" };

	private static HashSet<string>? _vanilla;

	public const string ImagesMetaPath = "common/data/levels/gta5/images.meta";

	public static VectorMapInfo Detect(IArchiveDirectory moddedRoot, IArchiveDirectory? cleanRoot, ContentXmlInfo? contentInfo, IReadOnlyList<PatchAction>? diffActions)
	{
		VectorMapInfo result = new VectorMapInfo();
		List<ScannedHost> list = new List<ScannedHost>();
		Scan(moddedRoot, "", 0, list);
		if (list.Count == 0)
		{
			return result;
		}
		string imagesMetaXml = null;
		try
		{
			IArchiveFile archiveFile = FindFile(moddedRoot, "common/data/levels/gta5/images.meta".Split('/'), 0);
			if (archiveFile != null)
			{
				imagesMetaXml = Encoding.UTF8.GetString(ContentXmlAnalyzer.GetRealFileBytes(archiveFile));
			}
		}
		catch
		{
		}
		List<ScannedHost> list2 = new List<ScannedHost>();
		if (cleanRoot != null)
		{
			Scan(cleanRoot, "", 0, list2);
		}
		Dictionary<string, string> cleanByPath = list2.ToDictionary((ScannedHost h) => h.Path, (ScannedHost h) => h.Fingerprint, StringComparer.OrdinalIgnoreCase);
		list.RemoveAll((ScannedHost h) => h.Readable && cleanByPath.TryGetValue(h.Path, out var value) && value == h.Fingerprint);
		return Build(list, contentInfo, diffActions, imagesMetaXml);
	}

	public static VectorMapInfo DetectInPatch(IReadOnlyList<PatchAction> actions, Func<PatchAction, Stream?> openPatchFile, ContentXmlInfo? contentInfo, string? imagesMetaXml = null)
	{
		List<ScannedHost> list = new List<ScannedHost>();
		List<PatchAction> source = actions.Where((PatchAction a) => a.Type != ActionType.Delete && !string.IsNullOrEmpty(a.TargetPath)).ToList();
		foreach (PatchAction item2 in source.Where((PatchAction a) => a.IsWholeReplaceNestedRpf))
		{
			string text = item2.TargetPath.Replace('\\', '/');
			string fileName = Path.GetFileName(text);
			Stream stream = null;
			try
			{
				stream = openPatchFile(item2);
			}
			catch
			{
			}
			if (stream == null)
			{
				if (LooksLikeMapRpfName(text))
				{
					list.Add(new ScannedHost
					{
						Path = text,
						Readable = false
					});
				}
				continue;
			}
			using (stream)
			{
				IArchive archive;
				try
				{
					archive = RageArchiveWrapper7.Open(stream, fileName, leaveOpen: true);
				}
				catch
				{
					if (LooksLikeMapRpfName(text))
					{
						list.Add(new ScannedHost
						{
							Path = text,
							Readable = false
						});
					}
					goto end_IL_00c6;
				}
				using (archive)
				{
					ScannedHost scannedHost = new ScannedHost
					{
						Path = text
					};
					CollectTiles(archive.Root, scannedHost);
					if (scannedHost.Tiles.Count > 0)
					{
						scannedHost.Fingerprint = HashLines(scannedHost.Tiles);
						list.Add(scannedHost);
					}
					Scan(archive.Root, text + "/", 1, list);
				}
				end_IL_00c6:;
			}
		}
		foreach (IGrouping<string, (PatchAction, string)> item3 in (from a in source
			where !a.IsWholeReplaceNestedRpf
			select (a: a, path: a.TargetPath.Replace('\\', '/')) into x
			where x.path.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase) && BigMapService.LooksLikeMinimapAsset(Path.GetFileName(x.path)) && x.path.Contains(".rpf/", StringComparison.OrdinalIgnoreCase)
			select x).GroupBy(((PatchAction a, string path) x) => x.path.Substring(0, x.path.LastIndexOf(".rpf/", StringComparison.OrdinalIgnoreCase) + 4), StringComparer.OrdinalIgnoreCase))
		{
			ScannedHost scannedHost2 = new ScannedHost
			{
				Path = item3.Key
			};
			foreach (var item4 in item3)
			{
				PatchAction item = item4.Item1;
				string fileName2 = Path.GetFileName(item4.Item2);
				byte[] array = null;
				try
				{
					using Stream stream2 = openPatchFile(item);
					if (stream2 != null)
					{
						using MemoryStream memoryStream = new MemoryStream();
						stream2.CopyTo(memoryStream);
						array = memoryStream.ToArray();
					}
				}
				catch
				{
				}
				scannedHost2.Tiles.Add((array != null) ? TileLine(fileName2, array) : (fileName2.ToLowerInvariant() + ":" + (item.Sha256 ?? "").ToUpperInvariant()));
				scannedHost2.Bytes += item.Size;
			}
			scannedHost2.Fingerprint = HashLines(scannedHost2.Tiles);
			list.Add(scannedHost2);
		}
		return Build(list, contentInfo, actions, imagesMetaXml);
	}

	private static VectorMapInfo Build(List<ScannedHost> found, ContentXmlInfo? contentInfo, IReadOnlyList<PatchAction>? diffActions, string? imagesMetaXml)
	{
		VectorMapInfo vectorMapInfo = new VectorMapInfo();
		HashSet<string> enabled = new HashSet<string>(contentInfo?.AllFilesToEnable ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
		HashSet<string> inImagesMeta = ImagesMetaRpfs(imagesMetaXml);
		HashSet<string> hashSet = VanillaTiles();
		List<string> list = new List<string>();
		foreach (ScannedHost item in found)
		{
			string text = LoadedHow(item.Path, enabled, inImagesMeta);
			if (item.Readable || !(text == "not-enabled"))
			{
				int num = Enumerable.Count(item.Tiles, hashSet.Contains);
				if (item.Tiles.Count > 0 && num == item.Tiles.Count)
				{
					Console.WriteLine($"[VectorMap] {item.Path}: все {item.Tiles.Count} плиток ванильные - не карта");
				}
				else
				{
					vectorMapInfo.Hosts.Add(new VectorMapHost
					{
						Path = item.Path,
						Loaded = text,
						YddCount = item.Tiles.Count,
						YddBytes = item.Bytes,
						VanillaYddCount = num,
						Readable = item.Readable
					});
					list.AddRange(item.Tiles);
				}
			}
		}
		if (vectorMapInfo.Hosts.Count == 0)
		{
			return vectorMapInfo;
		}
		vectorMapInfo.IsFound = true;
		vectorMapInfo.YddCount = vectorMapInfo.Hosts.Sum((VectorMapHost h) => h.YddCount);
		vectorMapInfo.CustomYddCount = vectorMapInfo.YddCount - vectorMapInfo.Hosts.Sum((VectorMapHost h) => h.VanillaYddCount);
		if (list.Count > 0)
		{
			vectorMapInfo.Fingerprint = HashLines(list).Substring(0, 16);
		}
		if (diffActions != null)
		{
			vectorMapInfo.Companions = FindCompanions(diffActions);
		}
		foreach (VectorMapHost host in vectorMapInfo.Hosts)
		{
			Console.WriteLine($"[VectorMap] {host.Path}: {host.YddCount} ydd (ванильных {host.VanillaYddCount}), {host.YddBytes / 1024} КБ, {host.Loaded}" + (host.Readable ? "" : " (не прочитался, по имени)"));
		}
		Console.WriteLine("[VectorMap] отпечаток " + vectorMapInfo.Fingerprint + ", сопутствующие: " + ((vectorMapInfo.Companions.Count == 0) ? "нет" : string.Join(", ", vectorMapInfo.Companions)));
		return vectorMapInfo;
	}

	private static void Scan(IArchiveDirectory dir, string prefix, int depth, List<ScannedHost> found)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (!archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(archiveFile is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			string text = prefix + archiveFile.Name;
			IArchive archive;
			try
			{
				archive = RageArchiveWrapper7.Open(archiveBinaryFile.GetStream(), archiveBinaryFile.Name, leaveOpen: true);
			}
			catch
			{
				if (LooksLikeMapRpfName(text))
				{
					found.Add(new ScannedHost
					{
						Path = text,
						Readable = false
					});
				}
				continue;
			}
			using (archive)
			{
				ScannedHost scannedHost = new ScannedHost
				{
					Path = text
				};
				try
				{
					CollectTiles(archive.Root, scannedHost);
					if (scannedHost.Tiles.Count > 0)
					{
						scannedHost.Fingerprint = HashLines(scannedHost.Tiles);
						found.Add(scannedHost);
					}
					if (depth + 1 < 4)
					{
						Scan(archive.Root, text + "/", depth + 1, found);
					}
				}
				catch (Exception ex)
				{
					Console.WriteLine($"[VectorMap] {text}: {ex.GetType().Name}: {ex.Message}");
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			Scan(archiveDirectory, prefix + archiveDirectory.Name + "/", depth, found);
		}
	}

	private static void CollectTiles(IArchiveDirectory dir, ScannedHost host)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (archiveFile.Name.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase) && BigMapService.LooksLikeMinimapAsset(archiveFile.Name))
			{
				using MemoryStream memoryStream = new MemoryStream();
				archiveFile.Export(memoryStream);
				host.Bytes += memoryStream.Length;
				host.Tiles.Add(TileLine(archiveFile.Name, memoryStream.ToArray()));
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			CollectTiles(directories[i], host);
		}
	}

	internal static string TileLine(string name, byte[] exported)
	{
		byte[] source = exported;
		if (exported.Length > 16 && exported[0] == 82 && exported[1] == 83 && exported[2] == 67)
		{
			try
			{
				using DeflateStream deflateStream = new DeflateStream(new MemoryStream(exported, 16, exported.Length - 16), CompressionMode.Decompress);
				using MemoryStream memoryStream = new MemoryStream();
				deflateStream.CopyTo(memoryStream);
				source = memoryStream.ToArray();
			}
			catch
			{
				source = exported;
			}
		}
		return name.ToLowerInvariant() + ":" + Convert.ToHexString(SHA256.HashData(source));
	}

	private static HashSet<string> VanillaTiles()
	{
		if (_vanilla != null)
		{
			return _vanilla;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			Assembly assembly = typeof(VectorMapDetector).Assembly;
			string text = assembly.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith("vanilla_minimap_tiles.txt", StringComparison.OrdinalIgnoreCase));
			if (text != null)
			{
				using Stream stream = assembly.GetManifestResourceStream(text);
				using StreamReader streamReader = new StreamReader(stream);
				string text2;
				while ((text2 = streamReader.ReadLine()) != null)
				{
					if (!text2.StartsWith('#') && text2.Contains(':'))
					{
						hashSet.Add(text2.Trim());
					}
				}
			}
		}
		catch
		{
		}
		return _vanilla = hashSet;
	}

	public static List<string> TileLinesOfMapArchive(IArchiveDirectory mapRoot)
	{
		ScannedHost scannedHost = new ScannedHost();
		CollectTiles(mapRoot, scannedHost);
		return scannedHost.Tiles.OrderBy((string x) => x, StringComparer.Ordinal).ToList();
	}

	public static string FingerprintOfMapArchive(IArchiveDirectory mapRoot)
	{
		ScannedHost scannedHost = new ScannedHost();
		CollectTiles(mapRoot, scannedHost);
		if (scannedHost.Tiles.Count != 0)
		{
			return HashLines(scannedHost.Tiles).Substring(0, 16);
		}
		return "";
	}

	internal static HashSet<string> ImagesMetaRpfs(string? xml)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (string.IsNullOrEmpty(xml))
		{
			return hashSet;
		}
		foreach (Match item in Regex.Matches(xml, "<filename>\\s*([^<]+?\\.rpf)\\s*</filename>", RegexOptions.IgnoreCase))
		{
			string text = item.Groups[1].Value.Replace('\\', '/');
			(string, string)[] array = new (string, string)[3]
			{
				("update:/%PLATFORM%/", "x64/"),
				("platform:/", "x64/"),
				("update:/", "")
			};
			for (int i = 0; i < array.Length; i++)
			{
				var (text2, text3) = array[i];
				if (text.StartsWith(text2, StringComparison.OrdinalIgnoreCase))
				{
					string text4 = text;
					int length = text2.Length;
					text = text3 + text4.Substring(length, text4.Length - length);
					break;
				}
			}
			hashSet.Add(text);
		}
		return hashSet;
	}

	private static IArchiveFile? FindFile(IArchiveDirectory dir, string[] parts, int i)
	{
		if (i == parts.Length - 1)
		{
			return dir.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
		}
		IArchiveDirectory archiveDirectory = dir.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			return FindFile(archiveDirectory, parts, i + 1);
		}
		return null;
	}

	private static bool LooksLikeMapRpfName(string path)
	{
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(path);
		if (!path.Equals("x64/levels/gta5/minimap.rpf", StringComparison.OrdinalIgnoreCase) && !path.Equals("x64/levels/gta5/spexvector.rpf", StringComparison.OrdinalIgnoreCase) && (!fileNameWithoutExtension.Contains("map", StringComparison.OrdinalIgnoreCase) || fileNameWithoutExtension.Contains("mini", StringComparison.OrdinalIgnoreCase)))
		{
			return fileNameWithoutExtension.Contains("vector", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static string LoadedHow(string path, HashSet<string> enabled, HashSet<string> inImagesMeta)
	{
		if (path.Equals("x64/levels/gta5/minimap.rpf", StringComparison.OrdinalIgnoreCase) || path.Equals("x64/levels/gta5/spexvector.rpf", StringComparison.OrdinalIgnoreCase))
		{
			return "canonical";
		}
		if (enabled.Contains(path))
		{
			return "filesToEnable";
		}
		if (inImagesMeta.Contains(path))
		{
			return "images.meta";
		}
		if (path.Contains("dlcpacks/", StringComparison.OrdinalIgnoreCase))
		{
			return "dlc";
		}
		return "not-enabled";
	}

	private static List<string> FindCompanions(IReadOnlyList<PatchAction> actions)
	{
		List<string> list = new List<string>();
		List<string> source = (from a in actions
			where a.Type != ActionType.Delete && !string.IsNullOrEmpty(a.TargetPath)
			select a.TargetPath.Replace('\\', '/')).ToList();
		string[] companionNames = CompanionNames;
		foreach (string name in companionNames)
		{
			if (source.Any((string t) => t.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase) || t.Equals(name, StringComparison.OrdinalIgnoreCase)))
			{
				list.Add(name);
			}
		}
		int num2 = Enumerable.Count(source, (string t) => t.Contains("scaleform_generic.rpf/", StringComparison.OrdinalIgnoreCase) && BigMapAnalyzer.CanonTiles.Any((string c) => t.EndsWith("/" + c, StringComparison.OrdinalIgnoreCase)));
		if (num2 > 0)
		{
			list.Add($"generic:{num2}");
		}
		return list;
	}

	private static string HashLines(IEnumerable<string> lines)
	{
		string s = string.Join("\n", lines.OrderBy((string x) => x, StringComparer.Ordinal));
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
	}
}
