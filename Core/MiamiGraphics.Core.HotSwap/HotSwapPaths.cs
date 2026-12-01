using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.HotSwap;

public static class HotSwapPaths
{
	public static readonly string[] RelPaths = new string[7] { "update\\update.rpf", "update\\update2.rpf", "update\\x64\\dlcpacks\\patchday18ng\\dlc.rpf", "update\\x64\\dlcpacks\\patchday11ng\\dlc.rpf", "update\\x64\\dlcpacks\\patch2024_01\\dlc.rpf", "update\\x64\\dlcpacks\\mpairraces\\dlc.rpf", "update\\x64\\dlcpacks\\mpxmas_604490\\dlc.rpf" };

	public const string UpdateRel = "update\\update.rpf";

	private const string SfxDirRel = "x64\\audio\\sfx";

	public static readonly IReadOnlyDictionary<string, long> EnvPackStockLength = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
	{
		["update\\x64\\dlcpacks\\mpairraces\\dlc.rpf"] = 82458624L,
		["update\\x64\\dlcpacks\\mpxmas_604490\\dlc.rpf"] = 46061568L
	};

	public static List<string> TowardMods(IEnumerable<string> set)
	{
		return Pair(set, "update\\update2.rpf", "update\\update.rpf");
	}

	public static List<string> TowardClean(IEnumerable<string> set)
	{
		return Pair(set, "update\\update.rpf", "update\\update2.rpf");
	}

	private static List<string> Pair(IEnumerable<string> set, string first, string second)
	{
		List<string> list = set.ToList();
		int num = list.FindIndex((string r) => NormalizeRel(r ?? "").Equals(first, StringComparison.OrdinalIgnoreCase));
		int num2 = list.FindIndex((string r) => NormalizeRel(r ?? "").Equals(second, StringComparison.OrdinalIgnoreCase));
		if (num < 0 || num2 < 0 || num < num2)
		{
			return list;
		}
		string item = list[num];
		list.RemoveAt(num);
		list.Insert(num2, item);
		return list;
	}

	public static string ImageRoot(string gtaRoot)
	{
		return HotSwapStore.Resolve(gtaRoot);
	}

	public static string ImageRoot(string gtaRoot, HotSwapMethod method, string? storeRoot)
	{
		return HotSwapStore.RootFor(gtaRoot, method, storeRoot);
	}

	public static string GamePath(string gtaRoot, string rel)
	{
		return Path.Combine(gtaRoot, rel);
	}

	public static string ModdedPath(string gtaRoot, string rel)
	{
		return Path.Combine(ImageRoot(gtaRoot), "modded", rel);
	}

	public static string CleanPath(string gtaRoot, string rel)
	{
		return Path.Combine(ImageRoot(gtaRoot), "clean", rel);
	}

	public static string JournalPath(string gtaRoot)
	{
		return Path.Combine(ImageRoot(gtaRoot), "journal.json");
	}

	public static string AgentStatePath(string gtaRoot)
	{
		return Path.Combine(ImageRoot(gtaRoot), "agent.json");
	}

	public static string SetPath(string gtaRoot)
	{
		return Path.Combine(ImageRoot(gtaRoot), "swapset.json");
	}

	public static bool VolumeSupported(string gtaRoot, out string? reason)
	{
		HotSwapMode hotSwapMode = HotSwapModeStore.Read();
		return VolumeSupported(gtaRoot, HotSwapPlan.Normalize(hotSwapMode.Method), hotSwapMode.StoreRoot, out reason);
	}

	public static bool VolumeSupported(string gtaRoot, HotSwapMethod method, string? storeRoot, out string? reason)
	{
		reason = null;
		try
		{
			HotSwapPlan hotSwapPlan = HotSwapPlan.For(method);
			string pathRoot = Path.GetPathRoot(Path.GetFullPath(gtaRoot));
			if (hotSwapPlan.Store == HotSwapStoreKind.CustomFolder && !string.IsNullOrWhiteSpace(storeRoot) && IsInside(Path.GetFullPath(storeRoot), Path.GetFullPath(gtaRoot)))
			{
				reason = Loc.T("error.hotSwapStoreInsideGame");
				return false;
			}
			string pathRoot2 = Path.GetPathRoot(Path.GetFullPath(HotSwapStore.RootFor(gtaRoot, method, storeRoot)));
			bool flag = string.Equals(pathRoot2.TrimEnd('\\'), pathRoot.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
			if (hotSwapPlan.RequireSameVolume && !flag)
			{
				reason = Loc.T("error.hotSwapNeedsSameDrive");
				return false;
			}
			DriveInfo driveInfo = new DriveInfo(pathRoot2);
			if (hotSwapPlan.RequireSameVolume && !string.Equals(driveInfo.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
			{
				reason = Loc.T("error.hotSwapNeedsNtfs", ("fs", driveInfo.DriveFormat));
				return false;
			}
			long num = 0L;
			long num2 = 0L;
			foreach (string item in ExistingRelPaths(gtaRoot))
			{
				long length = new FileInfo(GamePath(gtaRoot, item)).Length;
				num += length;
				if (length > num2)
				{
					num2 = length;
				}
			}
			long num3 = ((hotSwapPlan.Primitive == HotSwapPrimitive.SafeCopy) ? (num * 2) : num);
			long num4 = ((hotSwapPlan.Primitive == HotSwapPrimitive.SafeCopy) ? num2 : 0);
			if (flag)
			{
				num3 += num4;
				num4 = 0L;
			}
			if (driveInfo.AvailableFreeSpace < num3 + 536870912)
			{
				reason = Loc.T("error.hotSwapNoRoomForImage", ("drive", pathRoot2), ("gb", ((double)num3 / 1073741824.0).ToString("N1")));
				return false;
			}
			if (num4 > 0 && new DriveInfo(pathRoot).AvailableFreeSpace < num4 + 268435456)
			{
				reason = Loc.T("error.hotSwapNoRoomOnGameDrive", ("drive", pathRoot), ("gb", ((double)num4 / 1073741824.0).ToString("N1")));
				return false;
			}
			return true;
		}
		catch (Exception ex)
		{
			reason = ex.Message;
			return false;
		}
	}

	private static bool IsInside(string candidate, string parent)
	{
		string text = candidate.TrimEnd('\\', '/') + "\\";
		string value = parent.TrimEnd('\\', '/') + "\\";
		return text.StartsWith(value, StringComparison.OrdinalIgnoreCase);
	}

	public static string NormalizeRel(string rel)
	{
		return rel.Replace('/', '\\').Trim().TrimStart('\\');
	}

	public static List<string> NotProtected(IEnumerable<string?> archiveRels, IEnumerable<string> protectedRel)
	{
		HashSet<string> guarded = protectedRel.Select(NormalizeRel).ToHashSet(StringComparer.OrdinalIgnoreCase);
		return (from r in archiveRels
			where !string.IsNullOrWhiteSpace(r)
			select NormalizeRel(r) into r
			where !guarded.Contains(r)
			select r).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static List<string> ExistingRelPaths(string gtaRoot)
	{
		return RelPaths.Where((string r) => File.Exists(GamePath(gtaRoot, r))).Concat(SfxRelPaths(gtaRoot)).Concat(AwcHostRelPaths(gtaRoot))
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();
	}

	public static List<string> AwcHostRelPaths(string gtaRoot)
	{
		try
		{
			return AwcHostBackups.RelPaths(gtaRoot, AwcHostBackups.DefaultRoot);
		}
		catch
		{
			return new List<string>();
		}
	}

	public static List<string> DlcImageRelPaths(string gtaRoot)
	{
		List<string> list = new List<string>();
		try
		{
			string path = Path.Combine(ImageRoot(gtaRoot), "modded", "update", "x64", "dlcpacks");
			if (!Directory.Exists(path))
			{
				return list;
			}
			foreach (string item in Directory.EnumerateDirectories(path))
			{
				string text = Path.Combine("update", "x64", "dlcpacks", Path.GetFileName(item), "dlc.rpf");
				if (File.Exists(Path.Combine(ImageRoot(gtaRoot), "modded", text)))
				{
					list.Add(text);
				}
			}
		}
		catch
		{
		}
		return list;
	}

	public static List<string> SfxRelPaths(string gtaRoot)
	{
		List<string> list = new List<string>();
		try
		{
			string path = Path.Combine(gtaRoot, "x64\\audio\\sfx");
			if (!Directory.Exists(path))
			{
				return list;
			}
			foreach (string item in Directory.EnumerateFiles(path, "*.rpf"))
			{
				string text = Path.Combine("x64\\audio\\sfx", Path.GetFileName(item));
				if (SfxCleanSource(gtaRoot, text) != null)
				{
					list.Add(text);
				}
			}
		}
		catch
		{
		}
		return list;
	}

	public static List<string> SfxImageRelPaths(string gtaRoot)
	{
		List<string> list = new List<string>();
		try
		{
			string path = Path.Combine(ImageRoot(gtaRoot), "modded", "x64\\audio\\sfx");
			if (!Directory.Exists(path))
			{
				return list;
			}
			foreach (string item in Directory.EnumerateFiles(path, "*.rpf"))
			{
				list.Add(Path.Combine("x64\\audio\\sfx", Path.GetFileName(item)));
			}
		}
		catch
		{
		}
		return list;
	}

	public static bool EnvPackBackupIsStock(string rel, long backupLength, out long stockLength)
	{
		stockLength = 0L;
		if (string.IsNullOrEmpty(rel))
		{
			return true;
		}
		if (!EnvPackStockLength.TryGetValue(rel.Replace('/', '\\'), out stockLength))
		{
			return true;
		}
		return backupLength == stockLength;
	}

	public static bool IsSfx(string rel)
	{
		if (string.IsNullOrEmpty(rel))
		{
			return false;
		}
		return rel.Replace('/', '\\').StartsWith("x64\\audio\\sfx\\", StringComparison.OrdinalIgnoreCase);
	}

	public static string? SfxCleanSource(string gtaRoot, string rel)
	{
		string fileName = Path.GetFileName(rel);
		if (string.IsNullOrEmpty(fileName))
		{
			return null;
		}
		foreach (string item in SoundsBackupDirs())
		{
			try
			{
				string text = Path.Combine(item, fileName);
				if (File.Exists(text))
				{
					return text;
				}
			}
			catch
			{
			}
		}
		return null;
	}

	private static IEnumerable<string> SoundsBackupDirs()
	{
		string current = null;
		try
		{
			current = AppDataRoot.BackupDir("sounds");
		}
		catch
		{
		}
		if (!string.IsNullOrEmpty(current))
		{
			yield return current;
		}
		string text = null;
		try
		{
			text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "sounds_backup");
		}
		catch
		{
		}
		if (!string.IsNullOrEmpty(text) && !string.Equals(text, current, StringComparison.OrdinalIgnoreCase))
		{
			yield return text;
		}
	}
}
