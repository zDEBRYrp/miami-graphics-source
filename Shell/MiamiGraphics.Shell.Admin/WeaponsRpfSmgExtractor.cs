using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Shell.Admin;

public static class WeaponsRpfSmgExtractor
{
	public sealed record SmgArtifact(string BaseName, string WeaponPrefix, string InternalName, List<string> FileNames, string PerGunZipPath, string BaseYdrPath);

	public static List<SmgArtifact> Extract(string weaponsRpfPath, IEnumerable<GunpackWhitelistEntry> whitelist, string outputDir, string? logicalName = null)
	{
		List<SmgArtifact> list = new List<SmgArtifact>();
		List<GunpackWhitelistEntry> list2 = whitelist.Where((GunpackWhitelistEntry w) => w.IsSmgOverride).ToList();
		if (list2.Count == 0)
		{
			return list;
		}
		if (!File.Exists(weaponsRpfPath))
		{
			return list;
		}
		Directory.CreateDirectory(outputDir);
		List<(string, byte[])> list3 = new List<(string, byte[])>();
		try
		{
			using FileStream stream = new FileStream(weaponsRpfPath, FileMode.Open, FileAccess.Read, FileShare.Read);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, logicalName ?? Path.GetFileName(weaponsRpfPath), leaveOpen: true);
			CollectAllFiles(rageArchiveWrapper.Root, "", list3);
		}
		catch (Exception)
		{
			return list;
		}
		foreach (GunpackWhitelistEntry item3 in list2)
		{
			string text = item3.InternalName.ToLowerInvariant();
			string text2 = item3.WeaponPrefix.ToLowerInvariant();
			if (!text.StartsWith(text2, StringComparison.Ordinal))
			{
				continue;
			}
			string text3 = text.Substring(text2.Length);
			string value = text + ".";
			string value2 = text + "_";
			List<(string, byte[])> list4 = new List<(string, byte[])>();
			foreach (var item4 in list3)
			{
				string text4 = Path.GetFileName(item4.Item1).ToLowerInvariant();
				if (text4.StartsWith(value, StringComparison.Ordinal) || text4.StartsWith(value2, StringComparison.Ordinal))
				{
					list4.Add(item4);
				}
			}
			string baseFileLower = text + ".ydr";
			string hiFileLower = text + "_hi.ydr";
			(string, byte[]) tuple = list4.FirstOrDefault(((string FullName, byte[] Bytes) m) => Path.GetFileName(m.FullName).Equals(baseFileLower, StringComparison.OrdinalIgnoreCase));
			if (tuple.Item2 == null || tuple.Item2.Length == 0)
			{
				tuple = list4.FirstOrDefault(((string FullName, byte[] Bytes) m) => Path.GetFileName(m.FullName).Equals(hiFileLower, StringComparison.OrdinalIgnoreCase));
				if (tuple.Item2 == null || tuple.Item2.Length == 0)
				{
					continue;
				}
			}
			string text5 = Path.Combine(outputDir, text3 + ".zip");
			try
			{
				if (File.Exists(text5))
				{
					File.Delete(text5);
				}
				using FileStream stream2 = File.Create(text5);
				using ZipArchive zipArchive = new ZipArchive(stream2, ZipArchiveMode.Create);
				foreach (var item5 in list4.OrderBy(((string FullName, byte[] Bytes) x) => x.FullName, StringComparer.OrdinalIgnoreCase))
				{
					string item = item5.Item1;
					byte[] item2 = item5.Item2;
					string fileName = Path.GetFileName(item);
					using Stream stream3 = zipArchive.CreateEntry(fileName, CompressionLevel.Optimal).Open();
					stream3.Write(item2, 0, item2.Length);
				}
			}
			catch (Exception)
			{
				continue;
			}
			string text6 = Path.Combine(outputDir, text3 + ".ydr");
			try
			{
				File.WriteAllBytes(text6, tuple.Item2);
			}
			catch (Exception)
			{
				continue;
			}
			list.Add(new SmgArtifact(text3, item3.WeaponPrefix, item3.InternalName, list4.Select(((string FullName, byte[] Bytes) m) => Path.GetFileName(m.FullName)).OrderBy((string n) => n, StringComparer.OrdinalIgnoreCase).ToList(), text5, text6));
		}
		return list;
	}

	private static void CollectAllFiles(IArchiveDirectory dir, string currentPath, List<(string, byte[])> acc)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			string item = (string.IsNullOrEmpty(currentPath) ? archiveFile.Name : (currentPath + "/" + archiveFile.Name));
			try
			{
				using MemoryStream memoryStream = new MemoryStream();
				archiveFile.Export(memoryStream);
				acc.Add((item, memoryStream.ToArray()));
			}
			catch (Exception)
			{
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			string currentPath2 = (string.IsNullOrEmpty(currentPath) ? archiveDirectory.Name : (currentPath + "/" + archiveDirectory.Name));
			CollectAllFiles(archiveDirectory, currentPath2, acc);
		}
	}
}
