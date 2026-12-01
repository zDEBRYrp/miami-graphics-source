using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class CaptZonesService
{
	public const string FolderName = "capt_zones";

	public const string FileName = "heix.rpf";

	public const string Both = "both";

	public const string Capt = "capt";

	public const string Arena = "arena";

	public static string? ParseVariant(string? v)
	{
		return (v ?? "").Trim().ToLowerInvariant() switch
		{
			"both" => "both", 
			"capt" => "capt", 
			"arena" => "arena", 
			_ => null, 
		};
	}

	public static void Apply(string updateRpfPath, byte[] bytes)
	{
		if (bytes == null || bytes.Length == 0)
		{
			throw new ArgumentException("heix rpf bytes empty", "bytes");
		}
		OverlayPackService.Set(updateRpfPath, "capt_zones", "heix.rpf", bytes);
	}

	public static void Remove(string updateRpfPath)
	{
		OverlayPackService.Set(updateRpfPath, "capt_zones", "heix.rpf", null);
	}

	public static bool IsApplied(string updateRpfPath)
	{
		return OverlayPackService.IsApplied(updateRpfPath, "capt_zones", "heix.rpf");
	}

	public static string? VariantOf(IEnumerable<string> names)
	{
		bool flag = false;
		bool flag2 = false;
		foreach (string n in names)
		{
			if (OverlayModDetector.CaptZoneTokens.Any((string t) => (n ?? "").Contains(t, StringComparison.OrdinalIgnoreCase)))
			{
				flag = true;
			}
			if (OverlayModDetector.CaptArenaTokens.Any((string t) => (n ?? "").Contains(t, StringComparison.OrdinalIgnoreCase)))
			{
				flag2 = true;
			}
		}
		if (!(flag & flag2))
		{
			if (!flag)
			{
				if (!flag2)
				{
					return null;
				}
				return "arena";
			}
			return "capt";
		}
		return "both";
	}

	public static string? VariantOfPack(byte[] pack)
	{
		try
		{
			using MemoryStream stream = new MemoryStream(pack, writable: false);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, "heix.rpf", leaveOpen: true);
			List<string> names = new List<string>();
			Walk(rageArchiveWrapper.Root);
			return VariantOf(names);
			void Walk(IArchiveDirectory d)
			{
				IArchiveFile[] files = d.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					names.Add(archiveFile.Name ?? "");
				}
				IArchiveDirectory[] directories = d.GetDirectories();
				for (int i = 0; i < directories.Length; i++)
				{
					Walk(directories[i]);
				}
			}
		}
		catch
		{
			return null;
		}
	}

	public static string? InstalledVariant(string updateRpfPath)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			if (!(rageArchiveWrapper.Root.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals("capt_zones", StringComparison.OrdinalIgnoreCase))?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("heix.rpf", StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
			{
				return null;
			}
			using Stream stream = archiveBinaryFile.GetStream();
			using MemoryStream memoryStream = new MemoryStream();
			stream.CopyTo(memoryStream);
			return VariantOfPack(memoryStream.ToArray());
		}
		catch
		{
			return null;
		}
	}
}
