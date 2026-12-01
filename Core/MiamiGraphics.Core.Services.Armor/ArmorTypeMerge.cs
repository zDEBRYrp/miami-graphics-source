using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Services.CoreRedux;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Armor;

public static class ArmorTypeMerge
{
	private static readonly Regex TaskFileRx = new Regex("^task_(?:diff_)?(\\d{3})_", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public static bool BelongsTo(ArmorSlot slot, string folder, string fileName)
	{
		if (!string.Equals(folder, slot.Folder, StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		Match match = TaskFileRx.Match(fileName);
		if (match.Success)
		{
			return int.Parse(match.Groups[1].Value) == slot.Drawable;
		}
		return false;
	}

	public static byte[]? ReadInstalledArmorRpf(string updateRpfPath)
	{
		if (!File.Exists(updateRpfPath))
		{
			return null;
		}
		TailLayerScope tailLayerScope = TailLayerScope.For(updateRpfPath);
		using RageArchiveWrapper7 rageArchiveWrapper = ((tailLayerScope == null) ? RageArchiveWrapper7.Open(updateRpfPath) : null);
		IArchiveDirectory[] directories = (tailLayerScope?.View.Root ?? rageArchiveWrapper.Root).GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			IArchiveFile[] files = directories[i].GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				if (archiveFile.Name.EndsWith("armor.rpf", StringComparison.OrdinalIgnoreCase))
				{
					using (MemoryStream memoryStream = new MemoryStream())
					{
						archiveFile.Export(memoryStream);
						return memoryStream.ToArray();
					}
				}
			}
		}
		return null;
	}

	public static string Compose(string? lightRpf, IReadOnlyDictionary<ArmorType, string> typeRpfs, string outPath)
	{
		List<KeyValuePair<ArmorType, string>> list = (from kv in typeRpfs
			where ArmorTypes.InArmorRpf(kv.Key)
			orderby kv.Key
			select kv).ToList();
		List<ArmorSlot> source = list.SelectMany((KeyValuePair<ArmorType, string> kv) => ArmorSlots.ForType(kv.Key)).ToList();
		Dictionary<string, List<SyntheticArmorRpfBuilder.FileEntry>> folders = new Dictionary<string, List<SyntheticArmorRpfBuilder.FileEntry>>(StringComparer.OrdinalIgnoreCase);
		if (!string.IsNullOrEmpty(lightRpf))
		{
			foreach (var item in ReadAll(lightRpf))
			{
				var (folder, name, bytes) = item;
				if (!source.Any((ArmorSlot s) => BelongsTo(s, folder, name)))
				{
					Add(folder, name, bytes);
				}
			}
		}
		foreach (var (type, rpf) in list)
		{
			foreach (var item2 in ReadAll(rpf))
			{
				var (folder2, name2, bytes2) = item2;
				if (ArmorSlots.ForType(type).Any((ArmorSlot s) => BelongsTo(s, folder2, name2)))
				{
					Add(folder2, name2, bytes2);
				}
			}
		}
		if (folders.Count == 0)
		{
			throw new InvalidDataException("Общий rpf брони пуст: нет ни лёгкой брони, ни типов.");
		}
		SyntheticArmorRpfBuilder.BuildMulti(outPath, ((IEnumerable<KeyValuePair<string, List<SyntheticArmorRpfBuilder.FileEntry>>>)folders).ToDictionary((Func<KeyValuePair<string, List<SyntheticArmorRpfBuilder.FileEntry>>, string>)((KeyValuePair<string, List<SyntheticArmorRpfBuilder.FileEntry>> kv) => kv.Key), (Func<KeyValuePair<string, List<SyntheticArmorRpfBuilder.FileEntry>>, IList<SyntheticArmorRpfBuilder.FileEntry>>)((KeyValuePair<string, List<SyntheticArmorRpfBuilder.FileEntry>> kv) => kv.Value), (IEqualityComparer<string>?)StringComparer.OrdinalIgnoreCase));
		return outPath;
		void Add(string key, string text2, byte[] array)
		{
			if (!folders.TryGetValue(key, out List<SyntheticArmorRpfBuilder.FileEntry> value))
			{
				value = (folders[key] = new List<SyntheticArmorRpfBuilder.FileEntry>());
			}
			value.RemoveAll((SyntheticArmorRpfBuilder.FileEntry e) => e.FileName.Equals(text2, StringComparison.OrdinalIgnoreCase));
			value.Add(new SyntheticArmorRpfBuilder.FileEntry
			{
				FileName = text2,
				FileBytes = array,
				IsResource = IsRsc7(array)
			});
		}
	}

	public static string? Without(string rpf, ArmorType type, string outPath)
	{
		IReadOnlyList<ArmorSlot> source = ArmorSlots.ForType(type);
		Dictionary<string, IList<SyntheticArmorRpfBuilder.FileEntry>> dictionary = new Dictionary<string, IList<SyntheticArmorRpfBuilder.FileEntry>>(StringComparer.OrdinalIgnoreCase);
		foreach (var item in ReadAll(rpf))
		{
			var (folder, name, array) = item;
			if (!source.Any((ArmorSlot s) => BelongsTo(s, folder, name)))
			{
				if (!dictionary.TryGetValue(folder, out var value))
				{
					value = (dictionary[folder] = new List<SyntheticArmorRpfBuilder.FileEntry>());
				}
				value.Add(new SyntheticArmorRpfBuilder.FileEntry
				{
					FileName = name,
					FileBytes = array,
					IsResource = IsRsc7(array)
				});
			}
		}
		if (dictionary.Count == 0)
		{
			return null;
		}
		SyntheticArmorRpfBuilder.BuildMulti(outPath, dictionary);
		return outPath;
	}

	public static bool Contains(string rpf, ArmorType type)
	{
		IReadOnlyList<ArmorSlot> slots = ArmorSlots.ForType(type);
		return ReadNames(rpf).Any(((string Folder, string Name) x) => slots.Any((ArmorSlot s) => BelongsTo(s, x.Folder, x.Name)));
	}

	private static List<(string Folder, string Name)> ReadNames(string rpf)
	{
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(rpf);
		return rageArchiveWrapper.Root.GetDirectories().SelectMany((IArchiveDirectory d) => from f in d.GetFiles()
			select (d.Name, f.Name)).ToList();
	}

	private static List<(string Folder, string Name, byte[] Bytes)> ReadAll(string rpf)
	{
		List<(string, string, byte[])> list = new List<(string, string, byte[])>();
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(rpf);
		IArchiveDirectory[] directories = rageArchiveWrapper.Root.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			IArchiveFile[] files = archiveDirectory.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				using MemoryStream memoryStream = new MemoryStream();
				archiveFile.Export(memoryStream);
				list.Add((archiveDirectory.Name, archiveFile.Name, memoryStream.ToArray()));
			}
		}
		return list;
	}

	private static bool IsRsc7(byte[] d)
	{
		if (d.Length >= 4 && d[0] == 82 && d[1] == 83 && d[2] == 67)
		{
			return d[3] == 55;
		}
		return false;
	}
}
