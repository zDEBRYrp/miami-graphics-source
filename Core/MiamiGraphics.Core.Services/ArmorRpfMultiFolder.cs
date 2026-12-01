using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Services.CoreRedux;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class ArmorRpfMultiFolder
{
	private static readonly string[] CanonicalPedNamespaces = new string[4] { "mp_f_freemode_01_mp_f_january2016", "mp_m_freemode_01_mp_m_january2016", "mp_f_freemode_01_female_heist", "mp_m_freemode_01_male_heist" };

	private static readonly Regex YddNameRegex = new Regex("^task_\\d+_u\\.ydd$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static void Log(string s)
	{
	}

	public static bool ExpandToCanonicalPedNamespaces(string armorRpfPath)
	{
		byte[] before = SoundWearShadow.ExpandBefore(armorRpfPath);
		Stopwatch stopwatch = Stopwatch.StartNew();
		bool flag;
		using (SoundWearShadow.Quiet())
		{
			flag = ExpandInner(armorRpfPath);
		}
		SoundWearShadow.ExpandAfter(before, armorRpfPath, flag, null, stopwatch.ElapsedMilliseconds);
		return flag;
	}

	private static bool ExpandInner(string armorRpfPath)
	{
		if (string.IsNullOrWhiteSpace(armorRpfPath))
		{
			Log("path is empty - skip");
			return false;
		}
		if (!File.Exists(armorRpfPath))
		{
			Log("file missing: " + armorRpfPath + " - skip");
			return false;
		}
		Dictionary<string, List<(string FileName, byte[] Bytes, bool IsResource)>> folderGroups = new Dictionary<string, List<(string, byte[], bool)>>(StringComparer.OrdinalIgnoreCase);
		try
		{
			using FileStream stream = File.Open(armorRpfPath, FileMode.Open, FileAccess.Read, FileShare.Read);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, Path.GetFileName(armorRpfPath), leaveOpen: true);
			CollectFiles(rageArchiveWrapper.Root, "", folderGroups);
		}
		catch (Exception ex)
		{
			Log($"open failed: {ex.GetType().Name}: {ex.Message} - skip");
			return false;
		}
		if (folderGroups.Count == 0)
		{
			Log("no files found in armor RPF - skip");
			return false;
		}
		List<string> list = (from kv in folderGroups
			where kv.Value.Any(((string FileName, byte[] Bytes, bool IsResource) f) => YddNameRegex.IsMatch(f.FileName))
			select kv.Key).ToList();
		if (list.Count == 0)
		{
			Log("no folder contains task_*_u.ydd - not an armor pack, skip");
			return false;
		}
		List<string> list2 = CanonicalPedNamespaces.Where((string ns) => !folderGroups.ContainsKey(ns)).ToList();
		if (list2.Count == 0)
		{
			Log("all four canonical ped namespaces already present - no-op");
			return false;
		}
		foreach (string item in list2)
		{
			string text = PickDonor(item, list, folderGroups);
			if (text == null)
			{
				Log("no donor available for " + item + " - skip");
				continue;
			}
			folderGroups[item] = folderGroups[text].Select(((string FileName, byte[] Bytes, bool IsResource) f) => (FileName: f.FileName, Bytes: f.Bytes, IsResource: f.IsResource)).ToList();
			Log($"duplicated {text} -> {item} ({folderGroups[item].Count} files)");
		}
		Dictionary<string, IList<SyntheticArmorRpfBuilder.FileEntry>> dictionary = new Dictionary<string, IList<SyntheticArmorRpfBuilder.FileEntry>>(StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, List<(string, byte[], bool)>> item2 in folderGroups)
		{
			if (item2.Value.Count != 0)
			{
				dictionary[item2.Key] = item2.Value.Select(((string FileName, byte[] Bytes, bool IsResource) f) =>
				{
					SyntheticArmorRpfBuilder.FileEntry fileEntry = new SyntheticArmorRpfBuilder.FileEntry();
					(fileEntry.FileName, fileEntry.FileBytes, fileEntry.IsResource) = f;
					return fileEntry;
				}).ToList();
			}
		}
		string text2 = armorRpfPath + ".multifold.tmp";
		try
		{
			if (!SyntheticArmorRpfBuilder.BuildMulti(text2, dictionary))
			{
				Log("BuildMulti returned false - skip");
				return false;
			}
			File.Copy(text2, armorRpfPath, overwrite: true);
			File.Delete(text2);
		}
		catch (Exception ex2)
		{
			Log("repack/replace failed: " + ex2.GetType().Name + ": " + ex2.Message);
			try
			{
				if (File.Exists(text2))
				{
					File.Delete(text2);
				}
			}
			catch
			{
			}
			return false;
		}
		Log($"OK: armor.rpf now covers {dictionary.Count} ped namespace(s) (filled: {string.Join(", ", list2)})");
		return true;
	}

	private static string PickDonor(string missing, List<string> armorBearing, Dictionary<string, List<(string, byte[], bool)>> _)
	{
		if (armorBearing.Count == 0)
		{
			return null;
		}
		char missingGender = GuessGender(missing);
		if (missingGender != '?')
		{
			string text = armorBearing.FirstOrDefault((string d) => GuessGender(d) == missingGender);
			if (text != null)
			{
				return text;
			}
		}
		return armorBearing[0];
	}

	private static char GuessGender(string ns)
	{
		if (string.IsNullOrEmpty(ns))
		{
			return '?';
		}
		string text = ns.ToLowerInvariant();
		if (text.StartsWith("mp_f_") || text.Contains("female"))
		{
			return 'f';
		}
		if (text.StartsWith("mp_m_") || text.Contains("male"))
		{
			return 'm';
		}
		return '?';
	}

	private static void CollectFiles(IArchiveDirectory dir, string parentChain, Dictionary<string, List<(string, byte[], bool)>> groups)
	{
		string text = (string.IsNullOrEmpty(parentChain) ? "" : LastSegment(parentChain));
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (string.IsNullOrEmpty(archiveFile.Name))
			{
				continue;
			}
			bool item = LooksLikeResource(archiveFile.Name);
			byte[] array = TryExportBytes(archiveFile, parentChain + "/" + archiveFile.Name);
			if (array != null && array.Length != 0 && !string.IsNullOrEmpty(text))
			{
				if (!groups.TryGetValue(text, out var value))
				{
					value = (groups[text] = new List<(string, byte[], bool)>());
				}
				value.Add((archiveFile.Name, array, item));
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			string parentChain2 = (string.IsNullOrEmpty(parentChain) ? archiveDirectory.Name : (parentChain + "/" + archiveDirectory.Name));
			CollectFiles(archiveDirectory, parentChain2, groups);
		}
	}

	private static string LastSegment(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return "";
		}
		string[] array = path.Split(new char[1] { '/' }, StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			return "";
		}
		return array[^1];
	}

	private static bool LooksLikeResource(string fileName)
	{
		return SyntheticArmorRpfBuilder.IsRageResourceByExt(fileName);
	}

	private static byte[] TryExportBytes(IArchiveFile f, string pathForLog)
	{
		try
		{
			using MemoryStream memoryStream = new MemoryStream();
			f.Export(memoryStream);
			return memoryStream.ToArray();
		}
		catch (Exception ex)
		{
			Log($"export fail {pathForLog}: {ex.GetType().Name}: {ex.Message}");
			return null;
		}
	}
}
