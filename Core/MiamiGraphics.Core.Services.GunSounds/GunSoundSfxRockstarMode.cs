using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MiamiGraphics.Core.HotSwap;

namespace MiamiGraphics.Core.Services.GunSounds;

public static class GunSoundSfxRockstarMode
{
	public static List<string> ArchivesOutside(IEnumerable<(string? ArchiveRel, string? ArchiveDisk)> banks, string? gtaRoot, IEnumerable<string> protectedRel)
	{
		return HotSwapPaths.NotProtected(banks.Select(((string ArchiveRel, string ArchiveDisk) b) => RelOf(b.ArchiveRel, b.ArchiveDisk, gtaRoot)), protectedRel).OrderBy((string r) => r, StringComparer.OrdinalIgnoreCase).ToList();
	}

	private static string? RelOf(string? archiveRel, string? archiveDisk, string? gtaRoot)
	{
		if (!string.IsNullOrWhiteSpace(archiveRel))
		{
			return archiveRel;
		}
		if (string.IsNullOrWhiteSpace(archiveDisk))
		{
			return null;
		}
		if (!string.IsNullOrWhiteSpace(gtaRoot))
		{
			try
			{
				string relativePath = Path.GetRelativePath(Path.GetFullPath(gtaRoot), Path.GetFullPath(archiveDisk));
				if (!Path.IsPathRooted(relativePath) && !relativePath.StartsWith("..", StringComparison.Ordinal))
				{
					return relativePath;
				}
			}
			catch (Exception ex) when ((ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException) ? true : false)
			{
			}
		}
		return archiveDisk;
	}
}
