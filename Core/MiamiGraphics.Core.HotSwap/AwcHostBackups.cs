using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.System;
using MiamiGraphics.Core.System.Disk;

namespace MiamiGraphics.Core.HotSwap;

public static class AwcHostBackups
{
	public enum Plan
	{
		None,
		Take,
		Keep,
		Retake
	}

	private const string RegistryFile = "_written.json";

	private static readonly object Gate = new object();

	public const long FreeSpaceReserveBytes = 1073741824L;

	public static string DefaultRoot => AppDataRoot.BackupDir("sounds", "archives");

	public static bool Eligible(string? rel)
	{
		if (string.IsNullOrWhiteSpace(rel))
		{
			return false;
		}
		string[] array = HotSwapPaths.NormalizeRel(rel).Split('\\');
		if (array.Length != 5)
		{
			return false;
		}
		if (!array[0].Equals("update", StringComparison.OrdinalIgnoreCase) || !array[1].Equals("x64", StringComparison.OrdinalIgnoreCase) || !array[2].Equals("dlcpacks", StringComparison.OrdinalIgnoreCase) || !array[4].Equals("dlc.rpf", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		string text = array[3];
		if (text.Length == 0 || text == "." || text == ".." || text.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
		{
			return false;
		}
		string norm = string.Join("\\", array);
		return !HotSwapPaths.RelPaths.Any((string r) => r.Equals(norm, StringComparison.OrdinalIgnoreCase));
	}

	public static string BackupPath(string root, string rel)
	{
		return Path.Combine(root, HotSwapPaths.NormalizeRel(rel));
	}

	public static string? Existing(string root, string rel)
	{
		if (!Eligible(rel))
		{
			return null;
		}
		try
		{
			string text = BackupPath(root, rel);
			FileInfo fileInfo = new FileInfo(text);
			return (fileInfo.Exists && fileInfo.Length > 0) ? text : null;
		}
		catch
		{
			return null;
		}
	}

	public static List<string> RelPaths(string gtaRoot, string root)
	{
		List<string> list = new List<string>();
		try
		{
			string path = Path.Combine(root, "update", "x64", "dlcpacks");
			if (!Directory.Exists(path))
			{
				return list;
			}
			foreach (string item in Directory.EnumerateDirectories(path))
			{
				string text = Path.Combine("update", "x64", "dlcpacks", Path.GetFileName(item), "dlc.rpf");
				if (Existing(root, text) != null && File.Exists(HotSwapPaths.GamePath(gtaRoot, text)))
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

	public static void NoteWritten(string root, string gtaRoot, string rel)
	{
		if (!Eligible(rel))
		{
			return;
		}
		string value = HotSwapFileOps.ContentSig(HotSwapPaths.GamePath(gtaRoot, rel));
		if (string.IsNullOrEmpty(value))
		{
			return;
		}
		lock (Gate)
		{
			Dictionary<string, string> dictionary = ReadRegistry(root);
			dictionary[HotSwapPaths.NormalizeRel(rel)] = value;
			WriteRegistry(root, dictionary);
		}
	}

	public static bool? LiveAsWeLeftIt(string root, string gtaRoot, string rel)
	{
		string value;
		lock (Gate)
		{
			ReadRegistry(root).TryGetValue(HotSwapPaths.NormalizeRel(rel), out value);
		}
		if (string.IsNullOrEmpty(value))
		{
			return null;
		}
		string b = HotSwapFileOps.ContentSig(HotSwapPaths.GamePath(gtaRoot, rel));
		return string.Equals(value, b, StringComparison.Ordinal);
	}

	public static void Forget(string root, string rel)
	{
		lock (Gate)
		{
			Dictionary<string, string> dictionary = ReadRegistry(root);
			if (dictionary.Remove(HotSwapPaths.NormalizeRel(rel)))
			{
				WriteRegistry(root, dictionary);
			}
		}
	}

	private static Dictionary<string, string> ReadRegistry(string root)
	{
		try
		{
			string path = Path.Combine(root, "_written.json");
			if (!File.Exists(path))
			{
				return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			}
			Dictionary<string, string> dictionary = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
			return (dictionary == null) ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) : new Dictionary<string, string>(dictionary, StringComparer.OrdinalIgnoreCase);
		}
		catch
		{
			return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		}
	}

	private static void WriteRegistry(string root, Dictionary<string, string> map)
	{
		try
		{
			Directory.CreateDirectory(root);
			AtomicFile.WriteAllText(Path.Combine(root, "_written.json"), JsonSerializer.Serialize(map));
		}
		catch (Exception ex)
		{
			HotSwapLog.Write("awc-host", "подписи архивов не записаны: " + ex.Message);
		}
	}

	public static Plan Decide(bool backupExists, bool claimedByOthers, bool liveHasOurBytes, bool? liveAsWeLeftIt)
	{
		Plan result = (backupExists ? Plan.Keep : Plan.None);
		if (claimedByOthers | liveHasOurBytes)
		{
			return result;
		}
		if (liveAsWeLeftIt.HasValue)
		{
			if (liveAsWeLeftIt == true)
			{
				return result;
			}
			return (!backupExists) ? Plan.Take : Plan.Retake;
		}
		return (!backupExists) ? Plan.Take : Plan.Keep;
	}

	public static bool TryTake(string root, string gtaRoot, string rel, out string why)
	{
		why = "";
		if (!Eligible(rel))
		{
			why = "архив не подходит";
			return false;
		}
		string text = HotSwapPaths.GamePath(gtaRoot, rel);
		string text2 = BackupPath(root, rel);
		string text3 = text2 + ".tmp";
		try
		{
			long length = new FileInfo(text).Length;
			Directory.CreateDirectory(Path.GetDirectoryName(text2));
			long num = AppDataRoot.FreeSpaceBytes(text2);
			if (num > 0 && num < length + 1073741824)
			{
				why = $"мало места: нужно {length >> 20} МБ и запас, свободно {num >> 20} МБ";
				return false;
			}
			HotSwapFileOps.DeleteQuiet(text3);
			GovernedCopy.CopyFile(text, text3, overwrite: true, "копия " + rel);
			if (new FileInfo(text3).Length != length)
			{
				HotSwapFileOps.DeleteQuiet(text3);
				why = "копия не совпала по длине с архивом";
				return false;
			}
			File.Move(text3, text2, overwrite: true);
			Forget(root, rel);
			return true;
		}
		catch (Exception ex)
		{
			HotSwapFileOps.DeleteQuiet(text3);
			why = ex.GetType().Name + ": " + ex.Message;
			return false;
		}
	}

	public static void Drop(string root, string rel)
	{
		HotSwapFileOps.DeleteQuiet(BackupPath(root, rel));
		Forget(root, rel);
	}

	public static List<string> PruneUnclaimed(string root, string gtaRoot, IEnumerable<string> claimedRels, IEnumerable<string> frozenRels)
	{
		HashSet<string> hashSet = (from r in claimedRels.Concat(frozenRels)
			where !string.IsNullOrWhiteSpace(r)
			select r).Select(HotSwapPaths.NormalizeRel).ToHashSet(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		List<string> list2;
		try
		{
			string path = Path.Combine(root, "update", "x64", "dlcpacks");
			if (!Directory.Exists(path))
			{
				return list;
			}
			list2 = (from d in Directory.EnumerateDirectories(path)
				select Path.Combine("update", "x64", "dlcpacks", Path.GetFileName(d), "dlc.rpf") into r
				where File.Exists(BackupPath(root, r)) || File.Exists(BackupPath(root, r) + ".tmp")
				select r).ToList();
		}
		catch
		{
			return list;
		}
		foreach (string item in list2)
		{
			HotSwapFileOps.DeleteQuiet(BackupPath(root, item) + ".tmp");
			if (!hashSet.Contains(item) && File.Exists(BackupPath(root, item)) && LiveAsWeLeftIt(root, gtaRoot, item) != true)
			{
				Drop(root, item);
				list.Add(item);
			}
		}
		return list;
	}
}
