using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.Services.Mapping;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Injector;

public static class ModPackSanitizer
{
	private sealed class PackKeep
	{
		public readonly HashSet<uint> OwnArchetypes = new HashSet<uint>();

		public readonly HashSet<string> ValidManifests = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
	}

	public const int StubThresholdBytes = 1024;

	private static readonly string[] StubExtensions = new string[3] { ".ydr", ".ydd", ".yft" };

	private static readonly Regex VectorTile = new Regex("^minimap_(sea_)?\\d+_\\d+\\.ydd$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex RegionName = new Regex("^[a-z]{2,3}\\d_\\d", RegexOptions.CultureInvariant);

	public static byte[] Sanitize(byte[] rpfBytes, string logicalName, out List<string> removed, bool seal = true, Func<string, bool>? keepStub = null, List<string>? placeProps = null, List<string>? shrunk = null, Func<uint, bool>? knownItyp = null)
	{
		removed = new List<string>();
		if (rpfBytes.Length < 16)
		{
			return rpfBytes;
		}
		if (BitConverter.ToUInt32(rpfBytes, 0) != 1380992567)
		{
			return rpfBytes;
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_sanitize_" + Guid.NewGuid().ToString("N"));
		string text2 = SafePath.ResolveLeafInside(text, logicalName, Loc.T("misc.patchNestedRpfName"));
		Directory.CreateDirectory(text);
		try
		{
			File.WriteAllBytes(text2, rpfBytes);
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text2))
			{
				PackKeep keep = ScanPack(rageArchiveWrapper.Root, knownItyp ?? new Func<uint, bool>(VanillaItyps.Contains));
				List<(RageArchiveDirectory7, IRageArchiveEntry7, string)> list = new List<(RageArchiveDirectory7, IRageArchiveEntry7, string)>();
				Walk(rageArchiveWrapper.archive_.Root, list, "", keep, keepStub);
				foreach (var (rageArchiveDirectory, rageArchiveEntry, text3) in list)
				{
					rageArchiveDirectory.Files.Remove(rageArchiveEntry);
					removed.Add(rageArchiveEntry.Name + " (" + text3 + ")");
				}
				List<string> list2 = ((placeProps == null) ? new List<string>() : MappingModelLevels.ReduxPlacePropsIn(rageArchiveWrapper.Root));
				placeProps?.AddRange(list2);
				List<string> list3 = OversizedResourceShrinker.ShrinkIn(rageArchiveWrapper.Root, 100663296L);
				shrunk?.AddRange(list3);
				if (list.Count == 0 && list2.Count == 0 && list3.Count == 0)
				{
					return rpfBytes;
				}
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
			}
			if (seal)
			{
				ArchiveFixer.FixOrThrow(text2, logicalName);
			}
			return File.ReadAllBytes(text2);
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	public static List<string> StubFiles(IReadOnlyDictionary<string, byte[]> files)
	{
		HashSet<uint> hashSet = new HashSet<uint>();
		string key;
		byte[] value;
		foreach (KeyValuePair<string, byte[]> file in files)
		{
			file.Deconstruct(out key, out value);
			string text = key;
			byte[] data = value;
			if (!text.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			try
			{
				YtypFile ytypFile = new YtypFile();
				ytypFile.Load(data);
				Archetype[] array = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
				foreach (Archetype archetype in array)
				{
					if (archetype._BaseArchetypeDef.name.Hash != 0)
					{
						hashSet.Add(archetype._BaseArchetypeDef.name.Hash);
					}
					if (archetype._BaseArchetypeDef.assetName.Hash != 0)
					{
						hashSet.Add(archetype._BaseArchetypeDef.assetName.Hash);
					}
				}
			}
			catch
			{
			}
		}
		List<string> list = new List<string>();
		foreach (KeyValuePair<string, byte[]> file2 in files)
		{
			file2.Deconstruct(out key, out value);
			string text2 = key;
			byte[] array2 = value;
			if (StubExtensions.Contains(Path.GetExtension(text2), StringComparer.OrdinalIgnoreCase) && array2.Length < 1024)
			{
				string text3 = Path.GetFileNameWithoutExtension(text2).ToLowerInvariant();
				if (IsVanillaLikeName(text3) || !hashSet.Contains(JenkHash.GenHash(text3)))
				{
					list.Add(text2);
				}
			}
		}
		return list;
	}

	public static HashSet<uint> YtypHashesIn(string rpfPath)
	{
		HashSet<uint> set = new HashSet<uint>();
		using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(rpfPath))
		{
			Walk(rageArchiveWrapper.Root);
			return set;
		}
		void Walk(IArchiveDirectory d)
		{
			IArchiveFile[] files = d.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				if ((archiveFile.Name ?? "").EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase))
				{
					set.Add(JenkHash.GenHash(Path.GetFileNameWithoutExtension(archiveFile.Name).ToLowerInvariant()));
				}
			}
			IArchiveDirectory[] directories = d.GetDirectories();
			for (int i = 0; i < directories.Length; i++)
			{
				Walk(directories[i]);
			}
		}
	}

	private static PackKeep ScanPack(IArchiveDirectory root, Func<uint, bool>? knownItyp = null)
	{
		PackKeep keep = new PackKeep();
		HashSet<uint> ytyps = new HashSet<uint>();
		List<(string path, IArchiveFile f)> manifests = new List<(string, IArchiveFile)>();
		Pre(root, "");
		foreach (var (item, file) in manifests)
		{
			try
			{
				byte[] realFileBytes = ContentXmlAnalyzer.GetRealFileBytes(file);
				if (realFileBytes == null || realFileBytes.Length == 0)
				{
					continue;
				}
				YmfFile ymfFile = new YmfFile();
				ymfFile.Load(realFileBytes, null);
				if (ymfFile.Pso == null)
				{
					continue;
				}
				List<uint> list = new List<uint>();
				CImapDependency[] array = ymfFile.imapDependencies ?? Array.Empty<CImapDependency>();
				foreach (CImapDependency cImapDependency in array)
				{
					list.Add(cImapDependency.itypName.Hash);
				}
				YmfImapDependency2[] array2 = ymfFile.imapDependencies2 ?? Array.Empty<YmfImapDependency2>();
				foreach (YmfImapDependency2 ymfImapDependency in array2)
				{
					list.AddRange((ymfImapDependency.itypDepArray ?? Array.Empty<MetaHash>()).Select((MetaHash h) => h.Hash));
				}
				YmfItypDependency2[] array3 = ymfFile.itypDependencies2 ?? Array.Empty<YmfItypDependency2>();
				foreach (YmfItypDependency2 ymfItypDependency in array3)
				{
					list.Add(ymfItypDependency.Dep.itypName.Hash);
					list.AddRange((ymfItypDependency.itypDepArray ?? Array.Empty<MetaHash>()).Select((MetaHash h) => h.Hash));
				}
				list.RemoveAll((uint h) => h == 0);
				if (list.Count > 0 && list.All((uint h) => ytyps.Contains(h) || (knownItyp?.Invoke(h) ?? false)))
				{
					keep.ValidManifests.Add(item);
				}
			}
			catch
			{
			}
		}
		return keep;
		void Pre(IArchiveDirectory d, string prefix)
		{
			IArchiveFile[] files = d.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				string text = archiveFile.Name ?? "";
				if (text.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase))
				{
					ytyps.Add(JenkHash.GenHash(Path.GetFileNameWithoutExtension(text).ToLowerInvariant()));
					try
					{
						byte[] data;
						if (archiveFile is IArchiveResourceFile)
						{
							using MemoryStream memoryStream = new MemoryStream();
							archiveFile.Export(memoryStream);
							data = memoryStream.ToArray();
						}
						else
						{
							data = ContentXmlAnalyzer.GetRealFileBytes(archiveFile);
						}
						YtypFile ytypFile = new YtypFile();
						ytypFile.Load(data);
						Archetype[] array4 = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
						foreach (Archetype archetype in array4)
						{
							if (archetype._BaseArchetypeDef.name.Hash != 0)
							{
								keep.OwnArchetypes.Add(archetype._BaseArchetypeDef.name.Hash);
							}
							if (archetype._BaseArchetypeDef.assetName.Hash != 0)
							{
								keep.OwnArchetypes.Add(archetype._BaseArchetypeDef.assetName.Hash);
							}
						}
					}
					catch
					{
					}
				}
				else if (text.Equals("_manifest.ymf", StringComparison.OrdinalIgnoreCase))
				{
					manifests.Add((prefix + text.ToLowerInvariant(), archiveFile));
				}
			}
			IArchiveDirectory[] directories = d.GetDirectories();
			foreach (IArchiveDirectory archiveDirectory in directories)
			{
				Pre(archiveDirectory, prefix + (archiveDirectory.Name ?? "").ToLowerInvariant() + "/");
			}
		}
	}

	internal static bool IsVanillaLikeName(string stem)
	{
		if (!stem.StartsWith("prop_") && !stem.StartsWith("v_") && !stem.StartsWith("p_"))
		{
			return RegionName.IsMatch(stem);
		}
		return true;
	}

	private static void Walk(RageArchiveDirectory7 dir, List<(RageArchiveDirectory7, IRageArchiveEntry7, string)> victims, string prefix, PackKeep keep, Func<string, bool>? keepStub)
	{
		foreach (IRageArchiveEntry7 file in dir.Files)
		{
			string text = file.Name ?? "";
			string extension = Path.GetExtension(text);
			if (text.Equals("_manifest.ymf", StringComparison.OrdinalIgnoreCase))
			{
				if (!keep.ValidManifests.Contains(prefix + text.ToLowerInvariant()))
				{
					victims.Add((dir, file, "манифест зависимостей"));
				}
			}
			else if (string.IsNullOrEmpty(extension))
			{
				victims.Add((dir, file, "запись без расширения"));
			}
			else if (file is RageArchiveResourceFile7 rageArchiveResourceFile && StubExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase) && rageArchiveResourceFile.FileSize < 1024)
			{
				if (!VectorTile.IsMatch(text))
				{
					string text2 = Path.GetFileNameWithoutExtension(text).ToLowerInvariant();
					if ((IsVanillaLikeName(text2) || !keep.OwnArchetypes.Contains(JenkHash.GenHash(text2))) && (keepStub == null || !keepStub(text)))
					{
						victims.Add((dir, file, $"заглушка {rageArchiveResourceFile.FileSize} б"));
					}
				}
			}
			else if (file is RageArchiveBinaryFile7 { FileSize: 0u, FileUncompressedSize: 0u })
			{
				victims.Add((dir, file, "пустая запись"));
			}
		}
		foreach (RageArchiveDirectory7 directory in dir.Directories)
		{
			Walk(directory, victims, prefix + (directory.Name ?? "").ToLowerInvariant() + "/", keep, keepStub);
		}
	}
}
