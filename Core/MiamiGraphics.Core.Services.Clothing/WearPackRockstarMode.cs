using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services.Clothing;

public static class WearPackRockstarMode
{
	private static readonly Dictionary<string, string> SectionKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
	{
		["miami_clothing.rpf"] = "progress.clothing.title",
		["miami_clothing_late.rpf"] = "progress.clothing.title",
		["miami_overlays.rpf"] = "progress.overlays.title",
		["miami_anims.rpf"] = "progress.animations.title",
		["miami_nodirt.rpf"] = "progress.noDirt.title"
	};

	public static List<string> Sections(IEnumerable<string?> ours)
	{
		return (from n in ours
			where !string.IsNullOrWhiteSpace(n)
			select (!SectionKeys.TryGetValue(n, out string value)) ? n : Loc.T(value)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static string PackNow(string gameFile, string? moddedCopy)
	{
		if (string.IsNullOrEmpty(moddedCopy) || !File.Exists(moddedCopy))
		{
			return gameFile;
		}
		return moddedCopy;
	}

	public static bool ClothingIn(string patchday11, string patch2024)
	{
		if (!File.Exists(patchday11) || !BackpackDlcService.HasNestedRpf(patchday11, "miami_clothing.rpf"))
		{
			if (File.Exists(patch2024))
			{
				return BackpackDlcService.HasNestedRpf(patch2024, "miami_clothing_late.rpf");
			}
			return false;
		}
		return true;
	}
}
