using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Climbs;

public static class ClimbLookService
{
	public sealed record State(IReadOnlyList<ClimbSetDetector.FoundSet> Sets, bool Applied, bool Last);

	public const string Folder = "miami_climbs";

	public const string FileName = "look.rpf";

	public static string RelPath => "miami_climbs/look.rpf".ToLowerInvariant();

	public static void Set(string updateRpfPath, byte[]? bytes)
	{
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		OverlayPackService.SetOn(rageArchiveWrapper.Root, "miami_climbs", "look.rpf", bytes, Array.Empty<string>(), bytes != null);
		if (bytes == null)
		{
			IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals("miami_climbs", StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory != null && !archiveDirectory.GetFiles().Any() && !archiveDirectory.GetDirectories().Any())
			{
				try
				{
					rageArchiveWrapper.Root.DeleteDirectory(archiveDirectory);
				}
				catch
				{
				}
			}
		}
		rageArchiveWrapper.Flush();
	}

	public static bool IsApplied(string updateRpfPath)
	{
		return OverlayPackService.IsApplied(updateRpfPath, "miami_climbs", "look.rpf");
	}

	public static State Inspect(string updateRpfPath)
	{
		IReadOnlyList<ClimbSetDetector.FoundSet> readOnlyList = ClimbSetDetector.Detect(updateRpfPath, RelPath);
		bool flag = false;
		bool last = false;
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			List<string> list = ClimbSetDetector.DataFilesOrder(rageArchiveWrapper.Root);
			int mine = list.IndexOf(RelPath);
			flag = mine >= 0 && IsApplied(updateRpfPath);
			last = flag && readOnlyList.All((ClimbSetDetector.FoundSet s) => s.Order < mine);
		}
		catch
		{
		}
		return new State(readOnlyList, flag, last);
	}

	public static HashSet<string> KnownYmaps(string zalazyDir)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		ZalazyService.Variant[] all = ZalazyService.All;
		foreach (ZalazyService.Variant variant in all)
		{
			string text = Path.Combine(zalazyDir, variant.FileName);
			if (!File.Exists(text))
			{
				continue;
			}
			try
			{
				byte[] array = ClimbSetDetector.InspectFile(text, variant.RelPath)?.Ymap;
				if (array != null)
				{
					hashSet.Add(Convert.ToHexString(SHA256.HashData(array)).ToLowerInvariant());
				}
			}
			catch
			{
			}
		}
		return hashSet;
	}
}
