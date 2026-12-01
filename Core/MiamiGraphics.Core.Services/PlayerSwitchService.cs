using System;
using System.IO;
using System.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class PlayerSwitchService
{
	public const string FileName = "playerswitch.meta";

	public const string InternalPath = "common/data/playerswitch.meta";

	public static void Apply(string updateRpfPath, byte[] metaBytes)
	{
		if (metaBytes == null || metaBytes.Length == 0)
		{
			throw new ArgumentException("playerswitch.meta bytes empty", "metaBytes");
		}
		Mutate(updateRpfPath, enable: true, metaBytes);
	}

	public static void Remove(string updateRpfPath)
	{
		Mutate(updateRpfPath, enable: false, null);
	}

	public static bool IsApplied(string updateRpfPath)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			return FindDataDir(rageArchiveWrapper.Root, createMissing: false)?.GetFiles().Any((IArchiveFile f) => f.Name.Equals("playerswitch.meta", StringComparison.OrdinalIgnoreCase)) ?? false;
		}
		catch
		{
			return false;
		}
	}

	private static void Mutate(string updateRpfPath, bool enable, byte[]? metaBytes)
	{
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		MutateOn(rageArchiveWrapper.Root, enable, metaBytes);
		rageArchiveWrapper.Flush();
	}

	public static void MutateOn(IArchiveDirectory root, bool enable, byte[]? metaBytes)
	{
		if (enable && (metaBytes == null || metaBytes.Length == 0))
		{
			throw new ArgumentException("playerswitch.meta bytes empty", "metaBytes");
		}
		IArchiveDirectory archiveDirectory = FindDataDir(root, enable);
		if (archiveDirectory == null)
		{
			if (enable)
			{
				throw new InvalidOperationException("common/data directory not found in update.rpf.");
			}
			return;
		}
		IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("playerswitch.meta", StringComparison.OrdinalIgnoreCase));
		if (enable)
		{
			if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
			{
				archiveBinaryFile.Import(new MemoryStream(metaBytes));
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.UncompressedSize = (uint)metaBytes.Length;
			}
			else
			{
				IArchiveBinaryFile archiveBinaryFile2 = archiveDirectory.CreateBinaryFile();
				archiveBinaryFile2.Name = "playerswitch.meta";
				archiveBinaryFile2.Import(new MemoryStream(metaBytes));
				archiveBinaryFile2.IsCompressed = false;
				archiveBinaryFile2.IsEncrypted = false;
				archiveBinaryFile2.UncompressedSize = (uint)metaBytes.Length;
			}
		}
		else if (archiveFile != null)
		{
			try
			{
				archiveDirectory.DeleteFile(archiveFile);
			}
			catch
			{
			}
		}
	}

	private static IArchiveDirectory? FindDataDir(IArchiveDirectory root, bool createMissing)
	{
		return Descend(Descend(root, "common", createMissing), "data", createMissing);
	}

	private static IArchiveDirectory? Descend(IArchiveDirectory? dir, string name, bool createMissing)
	{
		if (dir == null)
		{
			return null;
		}
		IArchiveDirectory archiveDirectory = dir.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			return archiveDirectory;
		}
		if (!createMissing)
		{
			return null;
		}
		IArchiveDirectory archiveDirectory2 = dir.CreateDirectory();
		archiveDirectory2.Name = name;
		return archiveDirectory2;
	}
}
