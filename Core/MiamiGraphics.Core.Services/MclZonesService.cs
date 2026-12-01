using System;
using System.IO;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class MclZonesService
{
	public const string FolderName = "mcl_zones";

	public const string FileName = "mcl_zones.rpf";

	public const string MonoFileName = "mcl.rpf";

	public const string Lines = "lines";

	public const string Mono = "mono";

	public static string? ParseVariant(string? v)
	{
		string text = (v ?? "").Trim().ToLowerInvariant();
		if (!(text == "lines"))
		{
			if (text == "mono")
			{
				return "mono";
			}
			return null;
		}
		return "lines";
	}

	public static string FileOf(string variant)
	{
		if (!(ParseVariant(variant) == "mono"))
		{
			return "mcl_zones.rpf";
		}
		return "mcl.rpf";
	}

	public static void Apply(string updateRpfPath, byte[] bytes, string variant = "lines")
	{
		if (bytes == null || bytes.Length == 0)
		{
			throw new ArgumentException("mcl rpf bytes empty", "bytes");
		}
		_ = FileOf(variant) == "mcl_zones.rpf";
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		ApplyOn(rageArchiveWrapper.Root, bytes, variant);
		rageArchiveWrapper.Flush();
	}

	public static void ApplyOn(IArchiveDirectory root, byte[] bytes, string variant = "lines")
	{
		if (bytes == null || bytes.Length == 0)
		{
			throw new ArgumentException("mcl rpf bytes empty", "bytes");
		}
		string text = FileOf(variant);
		string file = ((text == "mcl_zones.rpf") ? "mcl.rpf" : "mcl_zones.rpf");
		OverlayPackService.SetOn(root, "mcl_zones", file, null, Array.Empty<string>(), last: false);
		OverlayPackService.SetOn(root, "mcl_zones", text, bytes, Array.Empty<string>(), last: false);
	}

	public static void Remove(string updateRpfPath)
	{
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		OverlayPackService.SetOn(rageArchiveWrapper.Root, "mcl_zones", "mcl.rpf", null, Array.Empty<string>(), last: false);
		OverlayPackService.SetOn(rageArchiveWrapper.Root, "mcl_zones", "mcl_zones.rpf", null, Array.Empty<string>(), last: false);
		rageArchiveWrapper.Flush();
	}

	public static bool IsApplied(string updateRpfPath)
	{
		return InstalledVariant(updateRpfPath) != null;
	}

	public static string? InstalledVariant(string updateRpfPath)
	{
		if (!OverlayPackService.IsApplied(updateRpfPath, "mcl_zones", "mcl_zones.rpf"))
		{
			if (!OverlayPackService.IsApplied(updateRpfPath, "mcl_zones", "mcl.rpf"))
			{
				return null;
			}
			return "mono";
		}
		return "lines";
	}
}
