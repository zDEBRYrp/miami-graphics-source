using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public static class OpenIvModsOverride
{
	public const string UpdateRpf = "update\\update.rpf";

	public const string GunsDlc = "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf";

	public const string SfxDir = "x64\\audio\\sfx";

	public static IReadOnlyList<string> Shadowed(string? gtaRoot)
	{
		try
		{
			if (string.IsNullOrWhiteSpace(gtaRoot))
			{
				return Array.Empty<string>();
			}
			string text = Path.Combine(gtaRoot, "mods");
			if (!Directory.Exists(text) || !File.Exists(Path.Combine(gtaRoot, "OpenIV.asi")))
			{
				return Array.Empty<string>();
			}
			if (MajesticAsiLoader.IgnoresGameFolderAsi(gtaRoot))
			{
				return Array.Empty<string>();
			}
			List<string> list = new List<string>();
			string[] array = new string[3] { "update\\update.rpf", "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf", "update\\x64\\dlcpacks\\patchday11ng\\dlc.rpf" };
			foreach (string text2 in array)
			{
				if (File.Exists(Path.Combine(text, text2)))
				{
					list.Add(text2);
				}
			}
			string path = Path.Combine(text, "x64\\audio\\sfx");
			if (Directory.Exists(path))
			{
				list.AddRange((from f in Directory.EnumerateFiles(path, "*.rpf")
					select Path.Combine("x64\\audio\\sfx", Path.GetFileName(f))).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase));
			}
			return list;
		}
		catch
		{
			return Array.Empty<string>();
		}
	}

	public static bool IsSfx(string rel)
	{
		return rel.Replace('/', '\\').StartsWith("x64\\audio\\sfx\\", StringComparison.OrdinalIgnoreCase);
	}

	public static string? Warning(IReadOnlyList<string> shadowed)
	{
		if (shadowed.Count == 0)
		{
			return null;
		}
		List<string> list = new List<string>();
		foreach (string item in shadowed.Where((string r) => !IsSfx(r)))
		{
			if (string.Equals(item, "update\\update.rpf", StringComparison.OrdinalIgnoreCase))
			{
				list.Add(Loc.T("warn.openIvMods.update"));
			}
			else if (string.Equals(item, "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf", StringComparison.OrdinalIgnoreCase))
			{
				list.Add(Loc.T("warn.openIvMods.guns"));
			}
			else if (string.Equals(item, "update\\x64\\dlcpacks\\patchday11ng\\dlc.rpf", StringComparison.OrdinalIgnoreCase))
			{
				list.Add(Loc.T("warn.openIvMods.backpacks"));
			}
		}
		List<string> list2 = shadowed.Where(IsSfx).Select(Path.GetFileName).ToList();
		if (list2.Count > 0)
		{
			list.Add(Loc.T("warn.openIvMods.sounds", ("names", string.Join(", ", list2))));
		}
		return Loc.T("warn.openIvMods", ("files", string.Join(", ", list)));
	}
}
