using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services.Billboards;

public static class BillboardPackager
{
	public static BillboardPacks Pack(BillboardBuild b, BillboardGameReader reader, BillboardInstallJournal? installed = null, string? backupDir = null)
	{
		ArgumentNullException.ThrowIfNull(b, "b");
		BillboardPacks billboardPacks = new BillboardPacks();
		List<BbBuiltFile> list = b.Files.Where((BbBuiltFile f) => f.Route == BillboardRoute.Overlay).ToList();
		if (list.Count > 0)
		{
			billboardPacks.Overlay = PackFolder(list);
			billboardPacks.OverlayFiles = list.Select((BbBuiltFile f) => f.Name.ToLowerInvariant()).ToList();
		}
		List<BbBuiltFile> list2 = b.Files.Where((BbBuiltFile f) => f.Route == BillboardRoute.Txds).ToList();
		if (list2.Count > 0)
		{
			billboardPacks.Txds = PackFolder(list2);
			billboardPacks.TxdFiles = list2.Select((BbBuiltFile f) => f.Name.ToLowerInvariant()).ToList();
		}
		foreach (IGrouping<(string, string), BbBuiltFile> item in from f in b.Files
			where f.Route == BillboardRoute.DlcPatch && f.Dlc != null && f.ContainerRel != null
			group f by (Dlc: f.Dlc.ToLowerInvariant(), Rel: f.ContainerRel.ToLowerInvariant()))
		{
			try
			{
				byte[] src = ContainerBase(reader, item.Key.Item1, item.Key.Item2, installed, backupDir) ?? throw new FileNotFoundException($"нет {item.Key.Item2} ни в update.rpf/dlc_patch/{item.Key.Item1}, ни в паке {item.Key.Item1}");
				string containerName = item.Key.Item2.Split('/').Last();
				Dictionary<string, byte[]> replace = item.ToDictionary((BbBuiltFile f) => f.InnerPath.ToLowerInvariant(), (BbBuiltFile f) => f.Bytes, StringComparer.OrdinalIgnoreCase);
				billboardPacks.DlcPatches.Add(new BbDlcPatchPack(item.Key.Item1, item.Key.Item2, CopyContainer(src, containerName, replace)));
			}
			catch (Exception ex) when (!(ex is OperationCanceledException))
			{
				foreach (BbBuiltFile item2 in item)
				{
					b.Report.Skipped.Add($"{item2.Name}: dlc_patch/{item.Key.Item1}/{item.Key.Item2} не собран ({ex.Message})");
				}
			}
		}
		return billboardPacks;
	}

	private static byte[]? ContainerBase(BillboardGameReader reader, string dlc, string rel, BillboardInstallJournal? installed, string? backupDir)
	{
		BbDlcPatchRecord bbDlcPatchRecord = installed?.DlcPatches?.FirstOrDefault((BbDlcPatchRecord r) => r.Dlc.Equals(dlc, StringComparison.OrdinalIgnoreCase) && r.Rel.Equals(rel, StringComparison.OrdinalIgnoreCase));
		if ((object)bbDlcPatchRecord != null)
		{
			if (bbDlcPatchRecord.HadOriginal && backupDir != null)
			{
				string path = BillboardInstaller.BackupPath(backupDir, dlc, rel);
				if (File.Exists(path))
				{
					return File.ReadAllBytes(path);
				}
			}
			return reader.ReadAt("update/x64/dlcpacks/" + dlc + "/dlc.rpf:" + rel);
		}
		return reader.ReadAt("update:dlc_patch/" + dlc + "/" + rel) ?? reader.ReadAt("update/x64/dlcpacks/" + dlc + "/dlc.rpf:" + rel);
	}

	private static byte[] PackFolder(IEnumerable<BbBuiltFile> files)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_billboards_pack_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			foreach (BbBuiltFile file in files)
			{
				File.WriteAllBytes(Path.Combine(text, file.Name.ToLowerInvariant()), file.Bytes);
			}
			return BigMapAnalyzer.RepackFolderToOpenRpf(text);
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

	internal static byte[] CopyContainer(byte[] src, string containerName, IReadOnlyDictionary<string, byte[]> replace)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_billboards_dlcpatch_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, containerName);
		try
		{
			Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(replace, StringComparer.OrdinalIgnoreCase);
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(new MemoryStream(src, writable: false), containerName))
			{
				using RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Create(text2);
				CopyDir(rageArchiveWrapper.Root, rageArchiveWrapper2.Root, "", dictionary);
				foreach (var (text4, bytes) in dictionary)
				{
					string[] array2 = text4.Split('/', StringSplitOptions.RemoveEmptyEntries);
					IArchiveDirectory archiveDirectory = rageArchiveWrapper2.Root;
					string[] subArray = array2[..^1];
					foreach (string part in subArray)
					{
						IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
						if (archiveDirectory2 == null)
						{
							archiveDirectory2 = archiveDirectory.CreateDirectory();
							archiveDirectory2.Name = part;
						}
						archiveDirectory = archiveDirectory2;
					}
					AddFile(archiveDirectory, array2[^1], bytes);
				}
				rageArchiveWrapper2.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper2.Flush();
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

	private static void CopyDir(IArchiveDirectory from, IArchiveDirectory to, string prefix, Dictionary<string, byte[]> left)
	{
		IArchiveFile[] files = from.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			string key = prefix + archiveFile.Name.ToLowerInvariant();
			if (left.Remove(key, out byte[] value))
			{
				AddFile(to, archiveFile.Name, value);
			}
			else if (archiveFile is RageArchiveResourceFileWrapper7 rageArchiveResourceFileWrapper && to.CreateResourceFile() is RageArchiveResourceFileWrapper7 rageArchiveResourceFileWrapper2)
			{
				byte[] raw = rageArchiveResourceFileWrapper.ExportRawBytes(out var systemFlags, out var graphicsFlags);
				rageArchiveResourceFileWrapper2.Name = archiveFile.Name;
				rageArchiveResourceFileWrapper2.ImportRaw(raw, systemFlags, graphicsFlags);
			}
			else if (archiveFile is IArchiveResourceFile archiveResourceFile)
			{
				using MemoryStream memoryStream = new MemoryStream();
				archiveResourceFile.Export(memoryStream);
				IArchiveResourceFile archiveResourceFile2 = to.CreateResourceFile();
				archiveResourceFile2.Name = archiveFile.Name;
				memoryStream.Position = 0L;
				archiveResourceFile2.Import(memoryStream);
			}
			else if (archiveFile is IArchiveBinaryFile)
			{
				AddBinary(to, archiveFile.Name, ZalazyService.ReadEntryDecoded(archiveFile));
			}
		}
		IArchiveDirectory[] directories = from.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			IArchiveDirectory archiveDirectory2 = to.CreateDirectory();
			archiveDirectory2.Name = archiveDirectory.Name;
			CopyDir(archiveDirectory, archiveDirectory2, prefix + archiveDirectory.Name.ToLowerInvariant() + "/", left);
		}
	}

	private static void AddFile(IArchiveDirectory dir, string name, byte[] bytes)
	{
		if (bytes.Length >= 4 && bytes[0] == 82 && bytes[1] == 83 && bytes[2] == 67 && bytes[3] == 55)
		{
			IArchiveResourceFile archiveResourceFile = dir.CreateResourceFile();
			archiveResourceFile.Name = name.ToLowerInvariant();
			archiveResourceFile.Import(new MemoryStream(bytes));
		}
		else
		{
			AddBinary(dir, name.ToLowerInvariant(), bytes);
		}
	}

	private static void AddBinary(IArchiveDirectory dir, string name, byte[] bytes)
	{
		IArchiveBinaryFile archiveBinaryFile = dir.CreateBinaryFile();
		archiveBinaryFile.Name = name;
		archiveBinaryFile.Import(new MemoryStream(bytes));
		archiveBinaryFile.IsCompressed = false;
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.UncompressedSize = (uint)bytes.Length;
	}
}
