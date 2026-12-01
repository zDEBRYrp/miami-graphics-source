using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.GameFonts;

public static class GameFontLibLocator
{
	public sealed record LibSlot(string Path, byte[] Live, byte[]? RestoreContainer = null, bool CreateFile = false)
	{
		public bool InPlace
		{
			get
			{
				if (RestoreContainer == null)
				{
					return !CreateFile;
				}
				return false;
			}
		}
	}

	public const string ContainerPath = "x64/data/cdimages/scaleform_platform_pc.rpf";

	public const string FileName = "font_lib_efigs_pc.gfx";

	public static bool LooksLikeLib(byte[]? b)
	{
		if (b == null || b.Length < 1000)
		{
			return false;
		}
		byte b2 = b[0];
		bool flag = ((b2 == 67 || b2 == 71) ? true : false);
		bool flag2 = flag && b[1] == 70 && b[2] == 88;
		b2 = b[0];
		flag = ((b2 == 67 || b2 == 70) ? true : false);
		bool flag3 = flag && b[1] == 87 && b[2] == 83;
		return flag2 | flag3;
	}

	public static LibSlot? Locate(string updateRpf)
	{
		byte[] bytesFromArchiveExactPath = PatchCustomizationSupport.GetBytesFromArchiveExactPath(updateRpf, "x64/data/cdimages/scaleform_platform_pc.rpf/font_lib_efigs_pc.gfx");
		if (LooksLikeLib(bytesFromArchiveExactPath))
		{
			return new LibSlot("x64/data/cdimages/scaleform_platform_pc.rpf/font_lib_efigs_pc.gfx", bytesFromArchiveExactPath);
		}
		foreach (string item in FindLoadedCopies(updateRpf))
		{
			byte[] bytesFromArchiveExactPath2 = PatchCustomizationSupport.GetBytesFromArchiveExactPath(updateRpf, item);
			if (LooksLikeLib(bytesFromArchiveExactPath2))
			{
				return new LibSlot(item, bytesFromArchiveExactPath2);
			}
		}
		return null;
	}

	public static LibSlot? Resolve(string updateRpf, IEnumerable<string?> cleanRpfs)
	{
		LibSlot libSlot = Locate(updateRpf);
		if ((object)libSlot != null)
		{
			return libSlot;
		}
		foreach (string cleanRpf in cleanRpfs)
		{
			if (string.IsNullOrWhiteSpace(cleanRpf) || !File.Exists(cleanRpf))
			{
				continue;
			}
			byte[] bytesFromArchiveExactPath = PatchCustomizationSupport.GetBytesFromArchiveExactPath(cleanRpf, "x64/data/cdimages/scaleform_platform_pc.rpf/font_lib_efigs_pc.gfx");
			if (LooksLikeLib(bytesFromArchiveExactPath))
			{
				if (HasContainer(updateRpf))
				{
					return new LibSlot("x64/data/cdimages/scaleform_platform_pc.rpf/font_lib_efigs_pc.gfx", bytesFromArchiveExactPath, null, CreateFile: true);
				}
				byte[] bytesFromArchiveExactPath2 = PatchCustomizationSupport.GetBytesFromArchiveExactPath(cleanRpf, "x64/data/cdimages/scaleform_platform_pc.rpf");
				if (bytesFromArchiveExactPath2 != null && bytesFromArchiveExactPath2.Length > 16 && BitConverter.ToUInt32(bytesFromArchiveExactPath2, 0) == 1380992567)
				{
					return new LibSlot("x64/data/cdimages/scaleform_platform_pc.rpf/font_lib_efigs_pc.gfx", bytesFromArchiveExactPath, bytesFromArchiveExactPath2);
				}
			}
		}
		return null;
	}

	public static bool NeedsWrite(LibSlot slot, byte[] next)
	{
		if (slot.InPlace)
		{
			return !next.AsSpan().SequenceEqual(slot.Live);
		}
		return true;
	}

	public static bool Write(string updateRpf, LibSlot slot, byte[] next)
	{
		byte[] restoreContainer = slot.RestoreContainer;
		List<string> skippedPaths;
		if (restoreContainer != null)
		{
			if (!PatchCustomizationSupport.ReplaceFilesInLiveArchive(updateRpf, new KeyValuePair<string, byte[]>[1]
			{
				new KeyValuePair<string, byte[]>("x64/data/cdimages/scaleform_platform_pc.rpf", restoreContainer)
			}, out int appliedCount, out skippedPaths, addMissingPlainPaths: true) || appliedCount != 1)
			{
				return false;
			}
			if (next.AsSpan().SequenceEqual(slot.Live))
			{
				return true;
			}
			return PatchCustomizationSupport.ReplaceFileInLiveArchive(updateRpf, slot.Path, next);
		}
		if (slot.CreateFile)
		{
			if (PatchCustomizationSupport.ReplaceFilesInLiveArchive(updateRpf, new KeyValuePair<string, byte[]>[1]
			{
				new KeyValuePair<string, byte[]>(slot.Path, next)
			}, out int appliedCount2, out skippedPaths, addMissingPlainPaths: true))
			{
				return appliedCount2 == 1;
			}
			return false;
		}
		return PatchCustomizationSupport.ReplaceFileInLiveArchive(updateRpf, slot.Path, next);
	}

	public static bool HasContainer(string updateRpf)
	{
		try
		{
			using IArchive archive = RageArchiveWrapper7.OpenRead(updateRpf);
			IArchiveDirectory archiveDirectory = archive.Root;
			string[] parts = "x64/data/cdimages/scaleform_platform_pc.rpf".Split('/');
			int i;
			for (i = 0; i < parts.Length - 1; i++)
			{
				if (archiveDirectory == null)
				{
					break;
				}
				archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			}
			return archiveDirectory?.GetFiles().Any((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)) ?? false;
		}
		catch
		{
			return false;
		}
	}

	public static List<string> FindLoadedCopies(string updateRpf)
	{
		List<string> list = new List<string>();
		byte[] contentXml = null;
		try
		{
			using (IArchive archive = RageArchiveWrapper7.OpenRead(updateRpf))
			{
				Collect(archive.Root, "", list, 0);
				if (list.Count == 0)
				{
					return list;
				}
				try
				{
					IArchiveFile archiveFile = archive.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
					if (archiveFile != null)
					{
						contentXml = PatchCustomizationSupport.GetRealFileBytes(archiveFile);
					}
				}
				catch
				{
				}
			}
			byte[] bytesFromArchiveExactPath = PatchCustomizationSupport.GetBytesFromArchiveExactPath(updateRpf, "common/data/levels/gta5/images.meta");
			HashSet<string> registered = OverlayModDetector.RegisteredRpfPaths(contentXml, bytesFromArchiveExactPath);
			return list.Where((string h) =>
			{
				if (!h.Equals("x64/data/cdimages/scaleform_platform_pc.rpf/font_lib_efigs_pc.gfx", StringComparison.OrdinalIgnoreCase))
				{
					string text = TopArchive(h);
					if (text != null)
					{
						return OverlayModDetector.GameLoads(text, registered);
					}
				}
				return false;
			}).ToList();
		}
		catch
		{
			return new List<string>();
		}
	}

	private static string? TopArchive(string path)
	{
		int num = path.IndexOf(".rpf/", StringComparison.OrdinalIgnoreCase);
		if (num >= 0)
		{
			return path.Substring(0, num + 4);
		}
		return null;
	}

	private static void Collect(IArchiveDirectory dir, string prefix, List<string> hits, int depth)
	{
		if (depth > 8)
		{
			return;
		}
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (archiveFile.Name.Equals("font_lib_efigs_pc.gfx", StringComparison.OrdinalIgnoreCase))
			{
				hits.Add(prefix + archiveFile.Name);
			}
			else
			{
				if (!archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(archiveFile is IArchiveBinaryFile archiveBinaryFile))
				{
					continue;
				}
				try
				{
					using Stream stream = archiveBinaryFile.GetStream();
					using IArchive archive = RageArchiveWrapper7.Open(stream, archiveFile.Name, leaveOpen: true);
					Collect(archive.Root, prefix + archiveFile.Name + "/", hits, depth + 1);
				}
				catch
				{
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			Collect(archiveDirectory, prefix + archiveDirectory.Name + "/", hits, depth + 1);
		}
	}
}
