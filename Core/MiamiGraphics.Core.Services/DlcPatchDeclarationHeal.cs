using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Injector;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class DlcPatchDeclarationHeal
{
	public sealed record Fix(string Pack, string Kind, string Path);

	private sealed class PackOnDisk : IDisposable
	{
		private readonly string _gtaRoot;

		private readonly string _pack;

		private List<RageArchiveWrapper7>? _arcs;

		private bool _unknown;

		private HashSet<string>? _declared;

		public PackOnDisk(string gtaRoot, string pack)
		{
			_gtaRoot = gtaRoot;
			_pack = pack;
		}

		public bool? Has(string rel)
		{
			if (_arcs == null && !_unknown)
			{
				Open();
			}
			if (_unknown || _arcs == null)
			{
				return null;
			}
			foreach (RageArchiveWrapper7 arc in _arcs)
			{
				if (Exists(arc.Root, rel))
				{
					return true;
				}
			}
			return false;
		}

		public bool? Declares(string rel)
		{
			if (_arcs == null && !_unknown)
			{
				Open();
			}
			if (_unknown || _arcs == null)
			{
				return null;
			}
			if (_declared == null)
			{
				try
				{
					HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
					foreach (RageArchiveWrapper7 arc in _arcs)
					{
						hashSet.UnionWith(DeclaredRels(FileIn(arc.Root, "content.xml"), arc.FileName + " (dlcpacks/" + _pack + ")!content.xml"));
					}
					_declared = hashSet;
				}
				catch
				{
					_unknown = true;
					return null;
				}
			}
			return _declared.Contains(rel);
		}

		private void Open()
		{
			List<string> list = new List<string>();
			string[] array = new string[2]
			{
				Path.Combine(_gtaRoot, "update", "x64", "dlcpacks", _pack),
				Path.Combine(_gtaRoot, "x64", "dlcpacks", _pack)
			};
			foreach (string path in array)
			{
				if (Directory.Exists(path))
				{
					list.AddRange(Directory.GetFiles(path, "*.rpf", SearchOption.TopDirectoryOnly));
				}
			}
			if (list.Count == 0)
			{
				_unknown = true;
				return;
			}
			_arcs = new List<RageArchiveWrapper7>();
			try
			{
				foreach (string item in list)
				{
					_arcs.Add(RageArchiveWrapper7.OpenRead(item));
				}
			}
			catch
			{
				_unknown = true;
			}
		}

		public void Dispose()
		{
			if (_arcs == null)
			{
				return;
			}
			foreach (RageArchiveWrapper7 arc in _arcs)
			{
				try
				{
					arc.Dispose();
				}
				catch
				{
				}
			}
			_arcs = null;
		}
	}

	private readonly record struct DataItem(string Filename, string FileType, string Block, int Start, int End);

	private readonly record struct ListPos(int OpenStart, int OpenEnd, int CloseStart, bool SelfClosed);

	private static readonly Regex FilenameRx = new Regex("<filename>\\s*(?<v>[^<]+?)\\s*</filename>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex FileTypeRx = new Regex("<fileType>\\s*(?<v>[^<]+?)\\s*</fileType>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex ListItemRx = new Regex("<Item>\\s*(?<v>[^<]+?)\\s*</Item>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex SetNameRx = new Regex("<changeSetName>\\s*(?<v>[^<]+?)\\s*</changeSetName>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex FileDatesRx = new Regex("<fileDates>(?<v>[\\s\\S]*?)</fileDates>", RegexOptions.Compiled);

	private static readonly Regex MountRx = new Regex("<deviceName>\\s*(?<dev>[^<:\\s]+)\\s*:/*\\s*</deviceName>\\s*<path>\\s*update:/+dlc_patch/(?<pack>[^/<\\s]+)/*\\s*</path>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public static IReadOnlyList<Fix> Check(string updateRpfPath, string? cleanUpdateRpfPath)
	{
		return Run(updateRpfPath, cleanUpdateRpfPath, write: false);
	}

	public static IReadOnlyList<Fix> Heal(string updateRpfPath, string? cleanUpdateRpfPath)
	{
		return Run(updateRpfPath, cleanUpdateRpfPath, write: true);
	}

	private static IReadOnlyList<Fix> Run(string updateRpfPath, string? cleanUpdateRpfPath, bool write)
	{
		List<Fix> list = new List<Fix>();
		if (string.IsNullOrWhiteSpace(cleanUpdateRpfPath) || !File.Exists(cleanUpdateRpfPath) || !File.Exists(updateRpfPath))
		{
			return list;
		}
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(cleanUpdateRpfPath))
		{
			using RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.OpenRead(updateRpfPath);
			IArchiveDirectory archiveDirectory = Descend(rageArchiveWrapper.Root, "dlc_patch");
			IArchiveDirectory archiveDirectory2 = Descend(rageArchiveWrapper2.Root, "dlc_patch");
			if (archiveDirectory == null || archiveDirectory2 == null)
			{
				return list;
			}
			IArchiveDirectory[] directories = archiveDirectory.GetDirectories();
			foreach (IArchiveDirectory cleanPack in directories)
			{
				string name = cleanPack.Name;
				IArchiveDirectory livePack = Descend(archiveDirectory2, name);
				if (livePack == null)
				{
					continue;
				}
				IArchiveFile archiveFile = FileIn(cleanPack, "content.xml");
				if (archiveFile != null)
				{
					IArchiveFile archiveFile2 = FileIn(livePack, "content.xml");
					if (archiveFile2 != null)
					{
						byte[] array = ZalazyService.ReadEntryDecoded(archiveFile, cleanUpdateRpfPath + "!dlc_patch/" + name + "/content.xml");
						byte[] array2 = ZalazyService.ReadEntryDecoded(archiveFile2, updateRpfPath + "!dlc_patch/" + name + "/content.xml");
						if (!array.AsSpan().SequenceEqual(array2))
						{
							(string Text, bool Bom) tuple = Decode(array2);
							string item = tuple.Text;
							bool item2 = tuple.Bom;
							string text = Merge(item, Decode(array).Text, (string rel) => Exists(cleanPack, rel) && Exists(livePack, rel), name, list);
							if (text != item)
							{
								dictionary["dlc_patch/" + name + "/content.xml"] = Encode(text, item2);
							}
						}
					}
				}
				IArchiveDirectory archiveDirectory3 = Descend(Descend(Descend(cleanPack, "x64"), "data"), "cacheloaderdata_dlc");
				IArchiveDirectory archiveDirectory4 = Descend(Descend(Descend(livePack, "x64"), "data"), "cacheloaderdata_dlc");
				if (archiveDirectory3 == null || archiveDirectory4 == null)
				{
					continue;
				}
				IArchiveFile[] files = archiveDirectory3.GetFiles();
				foreach (IArchiveFile archiveFile3 in files)
				{
					if (!archiveFile3.Name.EndsWith("_cache_y.dat", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					IArchiveFile archiveFile4 = FileIn(archiveDirectory4, archiveFile3.Name);
					if (archiveFile4 != null)
					{
						byte[] array3 = ZalazyService.ReadEntryDecoded(archiveFile3, $"{cleanUpdateRpfPath}!dlc_patch/{name}/x64/data/cacheloaderdata_dlc/{archiveFile3.Name}");
						byte[] array4 = ZalazyService.ReadEntryDecoded(archiveFile4, $"{updateRpfPath}!dlc_patch/{name}/x64/data/cacheloaderdata_dlc/{archiveFile3.Name}");
						if (!array3.AsSpan().SequenceEqual(array4) && IsOlderCache(array4, array3))
						{
							dictionary["dlc_patch/" + name + "/x64/data/cacheloaderdata_dlc/" + archiveFile3.Name] = array3;
							list.Add(new Fix(name, "cache", archiveFile3.Name));
						}
					}
				}
			}
		}
		if (!write || dictionary.Count == 0)
		{
			return list;
		}
		WriteEntries(updateRpfPath, dictionary);
		return list;
	}

	private static void WriteEntries(string updateRpfPath, Dictionary<string, byte[]> writes)
	{
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		foreach (var (text2, array2) in writes)
		{
			string[] array3 = text2.Split('/');
			IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root;
			for (int i = 0; i < array3.Length - 1; i++)
			{
				if (archiveDirectory == null)
				{
					break;
				}
				archiveDirectory = Descend(archiveDirectory, array3[i]);
			}
			IArchiveBinaryFile obj = (FileIn(archiveDirectory, array3[^1]) as IArchiveBinaryFile) ?? throw new InvalidOperationException(text2 + " in update.rpf is not a binary file");
			obj.Import(new MemoryStream(array2));
			obj.IsCompressed = false;
			obj.IsEncrypted = false;
			obj.UncompressedSize = (uint)array2.Length;
		}
		rageArchiveWrapper.Flush();
	}

	public static IReadOnlyList<Fix> CheckOrphans(string updateRpfPath, string? gtaRoot, string? cleanUpdateRpfPath = null)
	{
		return RunOrphans(updateRpfPath, gtaRoot, cleanUpdateRpfPath, write: false);
	}

	public static IReadOnlyList<Fix> PruneOrphans(string updateRpfPath, string? gtaRoot, string? cleanUpdateRpfPath = null)
	{
		return RunOrphans(updateRpfPath, gtaRoot, cleanUpdateRpfPath, write: true);
	}

	private static IReadOnlyList<Fix> RunOrphans(string updateRpfPath, string? gtaRoot, string? cleanUpdateRpfPath, bool write)
	{
		List<Fix> list = new List<Fix>();
		if (string.IsNullOrWhiteSpace(gtaRoot) || !Directory.Exists(gtaRoot) || !File.Exists(updateRpfPath))
		{
			return list;
		}
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		RageArchiveWrapper7 rageArchiveWrapper = null;
		try
		{
			if (!string.IsNullOrWhiteSpace(cleanUpdateRpfPath) && File.Exists(cleanUpdateRpfPath))
			{
				try
				{
					rageArchiveWrapper = RageArchiveWrapper7.OpenRead(cleanUpdateRpfPath);
				}
				catch
				{
					rageArchiveWrapper = null;
				}
			}
			IArchiveDirectory cleanPatch = Descend(rageArchiveWrapper?.Root, "dlc_patch");
			using RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.OpenRead(updateRpfPath);
			IArchiveDirectory archiveDirectory = Descend(rageArchiveWrapper2.Root, "dlc_patch");
			if (archiveDirectory == null)
			{
				return list;
			}
			Dictionary<string, HashSet<string>> dictionary2 = ReadMounts(rageArchiveWrapper2.Root, updateRpfPath);
			if (dictionary2.Count == 0)
			{
				return list;
			}
			IArchiveDirectory[] directories = archiveDirectory.GetDirectories();
			foreach (IArchiveDirectory livePack in directories)
			{
				string pack = livePack.Name;
				if (!dictionary2.TryGetValue(pack, out var value))
				{
					continue;
				}
				IArchiveFile archiveFile = FileIn(livePack, "content.xml");
				if (archiveFile == null)
				{
					continue;
				}
				(string Text, bool Bom) tuple = Decode(ZalazyService.ReadEntryDecoded(archiveFile, updateRpfPath + "!dlc_patch/" + pack + "/content.xml"));
				string item = tuple.Text;
				bool item2 = tuple.Bom;
				PackOnDisk disk = new PackOnDisk(gtaRoot, pack);
				try
				{
					HashSet<string> cleanRels = null;
					string text = Prune(item, value, (string rel) =>
					{
						if (rel.Contains(".rpf/", StringComparison.OrdinalIgnoreCase))
						{
							return (bool?)null;
						}
						if (Exists(livePack, rel))
						{
							return true;
						}
						bool? flag = disk.Has(rel);
						if (flag != false)
						{
							return flag;
						}
						bool? flag2 = disk.Declares(rel);
						if (flag2 != false)
						{
							if (flag2.HasValue)
							{
								return true;
							}
							return (bool?)null;
						}
						if (cleanRels == null)
						{
							cleanRels = DeclaredRels(FileIn(Descend(cleanPatch, pack), "content.xml"), cleanUpdateRpfPath + "!dlc_patch/" + pack + "/content.xml");
						}
						return cleanRels.Contains(rel);
					}, pack, list);
					if (text != item)
					{
						dictionary["dlc_patch/" + pack + "/content.xml"] = Encode(text, item2);
					}
				}
				finally
				{
					if (disk != null)
					{
						((IDisposable)disk).Dispose();
					}
				}
			}
		}
		finally
		{
			rageArchiveWrapper?.Dispose();
		}
		if (!write || dictionary.Count == 0)
		{
			return list;
		}
		WriteEntries(updateRpfPath, dictionary);
		return list;
	}

	private static HashSet<string> DeclaredRels(IArchiveFile? contentXml, string where)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (contentXml == null)
		{
			return hashSet;
		}
		string item = Decode(ZalazyService.ReadEntryDecoded(contentXml, where)).Text;
		(int, int)? tuple = Section(item, "dataFiles");
		if (!tuple.HasValue)
		{
			return hashSet;
		}
		foreach (DataItem item2 in DataItems(item, tuple.Value))
		{
			string text = DeviceRel(item2.Filename);
			if (text != null)
			{
				hashSet.Add(text.ToLowerInvariant());
			}
		}
		return hashSet;
	}

	internal static string Prune(string text, ISet<string> devices, Func<string, bool?> present, string pack, List<Fix> fixes)
	{
		(int, int)? tuple = Section(text, "dataFiles");
		if (!tuple.HasValue)
		{
			return text;
		}
		List<(int, int)> list = new List<(int, int)>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (DataItem item3 in DataItems(text, tuple.Value))
		{
			if (IsPatchRpf(item3, out string rel) && devices.Contains(DeviceOf(item3.Filename)) && present(rel) == false)
			{
				list.Add((item3.Start, item3.End));
				hashSet.Add(OrphanKey(item3.Filename));
				fixes.Add(new Fix(pack, "orphan", item3.Filename));
			}
		}
		if (list.Count == 0)
		{
			return text;
		}
		foreach (Match item4 in ListItemRx.Matches(text))
		{
			if ((item4.Index < tuple.Value.Item1 || item4.Index >= tuple.Value.Item2) && hashSet.Contains(OrphanKey(item4.Groups["v"].Value)))
			{
				list.Add((item4.Index, item4.Index + item4.Length));
			}
		}
		foreach (var item5 in list.OrderByDescending(((int Start, int End) c) => c.Start))
		{
			int item = item5.Item1;
			int item2 = item5.Item2;
			text = ContentXmlRepair.CutTag(text, item, item2);
		}
		return text;
	}

	private static Dictionary<string, HashSet<string>> ReadMounts(IArchiveDirectory root, string archivePath)
	{
		Dictionary<string, HashSet<string>> dictionary = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
		IArchiveFile archiveFile = FileIn(Descend(Descend(root, "common"), "data"), "extratitleupdatedata.meta");
		if (archiveFile == null)
		{
			return dictionary;
		}
		foreach (Match item in MountRx.Matches(Decode(ZalazyService.ReadEntryDecoded(archiveFile, archivePath + "!common/data/extratitleupdatedata.meta")).Text))
		{
			string value = item.Groups["pack"].Value;
			if (!dictionary.TryGetValue(value, out var value2))
			{
				value2 = (dictionary[value] = new HashSet<string>(StringComparer.OrdinalIgnoreCase));
			}
			value2.Add(item.Groups["dev"].Value.ToLowerInvariant());
		}
		return dictionary;
	}

	private static string DeviceOf(string v)
	{
		int num = v.IndexOf(":/", StringComparison.Ordinal);
		if (num > 0)
		{
			return v.Substring(0, num).Trim().ToLowerInvariant();
		}
		return "";
	}

	private static string OrphanKey(string v)
	{
		return DeviceOf(v) + ":/" + (DeviceRel(v) ?? "").ToLowerInvariant();
	}

	internal static string Merge(string live, string clean, Func<string, bool> existsInBoth, string pack, List<Fix> fixes)
	{
		string text = (live.Contains("\r\n") ? "\r\n" : "\n");
		string text2 = live;
		(int, int)? tuple = Section(clean, "dataFiles");
		(int, int)? tuple2 = Section(text2, "dataFiles");
		if (!tuple.HasValue || !tuple2.HasValue)
		{
			return live;
		}
		List<DataItem> list = DataItems(text2, tuple2.Value);
		HashSet<string> hashSet = new HashSet<string>(list.Select((DataItem i) => Norm(i.Filename)), StringComparer.OrdinalIgnoreCase);
		HashSet<string> added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<(int, string, string)> list2 = new List<(int, string, string)>();
		int num = -1;
		string item = "";
		foreach (DataItem item3 in DataItems(clean, tuple.Value))
		{
			string key = Norm(item3.Filename);
			if (hashSet.Contains(key))
			{
				DataItem dataItem = list.FirstOrDefault((DataItem x) => Norm(x.Filename) == key);
				if (dataItem.End > 0)
				{
					num = dataItem.End;
					item = IndentAt(text2, dataItem.Start);
				}
			}
			else
			{
				if (!IsPatchRpf(item3, out string rel) || !existsInBoth(rel))
				{
					continue;
				}
				hashSet.Add(key);
				added.Add(key);
				if (num < 0)
				{
					int item2 = tuple2.Value.Item2;
					string text3;
					if (list.Count <= 0)
					{
						text3 = IndentAt(text2, item2) + "  ";
					}
					else
					{
						text3 = IndentAt(text2, list[list.Count - 1].Start);
					}
					item = text3;
					int num2;
					if (list.Count <= 0)
					{
						num2 = Math.Max(tuple2.Value.Item1, LineStart(text2, item2) - text.Length);
					}
					else
					{
						num2 = list[list.Count - 1].End;
					}
					num = num2;
				}
				list2.Add((num, item, item3.Block));
				fixes.Add(new Fix(pack, "dataFiles", item3.Filename));
			}
		}
		text2 = Apply(text2, list2, text);
		if (added.Count == 0)
		{
			return text2;
		}
		foreach (Match item4 in SetNameRx.Matches(clean))
		{
			string value = item4.Groups["v"].Value;
			(int, int) cleanSet = SetExtent(clean, item4.Index);
			List<string> enabled = new List<string>();
			text2 = MergeList(text2, clean, cleanSet, value, "filesToEnable", text, (string v) =>
			{
				if (IsPlatform(v))
				{
					return false;
				}
				string text4 = DeviceRel(v);
				if (text4 == null || !text4.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
				{
					return false;
				}
				if (!added.Contains(Norm(v)))
				{
					return false;
				}
				enabled.Add(text4);
				return true;
			}, pack, fixes);
			if (enabled.Count == 0)
			{
				continue;
			}
			text2 = MergeList(text2, clean, cleanSet, value, "filesToInvalidate", text, (string v) =>
			{
				if (!IsPlatform(v))
				{
					return false;
				}
				string value2 = "x64/" + v.Substring(v.IndexOf(":/", StringComparison.Ordinal) + 2).Trim().TrimStart('/');
				return enabled.Contains(value2, StringComparer.OrdinalIgnoreCase);
			}, pack, fixes);
		}
		return text2;
	}

	private static string MergeList(string text, string clean, (int Start, int End) cleanSet, string setName, string list, string nl, Func<string, bool> want, string pack, List<Fix> fixes)
	{
		ListPos? listPos = ListExtent(clean, cleanSet, list);
		if (!listPos.HasValue || listPos.Value.SelfClosed)
		{
			return text;
		}
		Match match = SetNameRx.Matches(text).Cast<Match>().FirstOrDefault((Match m) => m.Groups["v"].Value.Equals(setName, StringComparison.OrdinalIgnoreCase));
		if (match == null)
		{
			return text;
		}
		(int, int) set = SetExtent(text, match.Index);
		ListPos? liveList = ListExtent(text, set, list);
		if (!liveList.HasValue)
		{
			return text;
		}
		List<(string V, int Start, int End)> liveItems = (liveList.Value.SelfClosed ? new List<(string, int, int)>() : (from Match m in ListItemRx.Matches(text.Substring(liveList.Value.OpenEnd, liveList.Value.CloseStart - liveList.Value.OpenEnd))
			select (V: m.Groups["v"].Value, Start: liveList.Value.OpenEnd + m.Index, End: liveList.Value.OpenEnd + m.Index + m.Length)).ToList());
		HashSet<string> hashSet = new HashSet<string>(liveItems.Select(((string V, int Start, int End) i) => Norm(i.V)), StringComparer.OrdinalIgnoreCase);
		List<(int, string)> list2 = new List<(int, string)>();
		int item = -1;
		foreach (Match item3 in ListItemRx.Matches(clean.Substring(listPos.Value.OpenEnd, listPos.Value.CloseStart - listPos.Value.OpenEnd)))
		{
			string v = item3.Groups["v"].Value;
			if (hashSet.Contains(Norm(v)))
			{
				item = liveItems.FindIndex(((string V, int Start, int End) x) => Norm(x.V) == Norm(v));
			}
			else if (want(v))
			{
				hashSet.Add(Norm(v));
				list2.Add((item, v));
				fixes.Add(new Fix(pack, list, v));
			}
		}
		if (list2.Count == 0)
		{
			return text;
		}
		if (liveList.Value.SelfClosed)
		{
			string value = IndentAt(text, liveList.Value.OpenStart);
			StringBuilder stringBuilder = new StringBuilder("<").Append(list).Append('>');
			foreach (var item4 in list2)
			{
				string item2 = item4.Item2;
				stringBuilder.Append(nl).Append(value).Append("  <Item>")
					.Append(item2)
					.Append("</Item>");
			}
			stringBuilder.Append(nl).Append(value).Append("</")
				.Append(list)
				.Append('>');
			return text.Remove(liveList.Value.OpenStart, liveList.Value.OpenEnd - liveList.Value.OpenStart).Insert(liveList.Value.OpenStart, stringBuilder.ToString());
		}
		string itemIndent = ((liveItems.Count > 0) ? IndentAt(text, liveItems[0].Start) : (IndentAt(text, liveList.Value.CloseStart) + "  "));
		List<(int, string, string)> plan = list2.Select(((int AfterLiveIndex, string Value) a) =>
		{
			int val = ((a.AfterLiveIndex >= 0) ? liveItems[a.AfterLiveIndex].End : ((liveItems.Count > 0) ? (LineStart(text, liveItems[0].Start) - nl.Length) : (LineStart(text, liveList.Value.CloseStart) - nl.Length)));
			return (Math.Max(val, liveList.Value.OpenEnd), itemIndent: itemIndent, "<Item>" + a.Value + "</Item>");
		}).ToList();
		return Apply(text, plan, nl);
	}

	private static string Apply(string text, List<(int At, string Indent, string Block)> plan, string nl)
	{
		if (plan.Count == 0)
		{
			return text;
		}
		StringBuilder stringBuilder = new StringBuilder(text);
		foreach (IGrouping<int, ((int, string, string), int)> item2 in from x in plan.Select(((int At, string Indent, string Block) p, int i) => (p: p, i: i))
			group x by x.p.At into g
			orderby g.Key descending
			select g)
		{
			StringBuilder stringBuilder2 = new StringBuilder();
			foreach (var item3 in item2.OrderBy((((int At, string Indent, string Block) p, int i) x) => x.i))
			{
				(int, string, string) item = item3.Item1;
				stringBuilder2.Append(nl).Append(item.Item2).Append(item.Item3);
			}
			stringBuilder.Insert(item2.Key, stringBuilder2.ToString());
		}
		return stringBuilder.ToString();
	}

	internal static bool IsOlderCache(byte[] live, byte[] clean)
	{
		Dictionary<uint, ulong> dictionary = FileDates(live);
		Dictionary<uint, ulong> dictionary2 = FileDates(clean);
		if (dictionary.Count == 0 || dictionary2.Count == 0)
		{
			return false;
		}
		bool result = dictionary.Count < dictionary2.Count;
		foreach (var (key, num3) in dictionary)
		{
			if (!dictionary2.TryGetValue(key, out var value) || num3 > value)
			{
				return false;
			}
			if (num3 < value)
			{
				result = true;
			}
		}
		return result;
	}

	private static Dictionary<uint, ulong> FileDates(byte[] bytes)
	{
		Dictionary<uint, ulong> dictionary = new Dictionary<uint, ulong>();
		Match match = FileDatesRx.Match(Encoding.Latin1.GetString(bytes));
		if (!match.Success)
		{
			return dictionary;
		}
		string[] array = match.Groups["v"].Value.Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string[] array2 = array[i].Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
			if (array2.Length == 2 && uint.TryParse(array2[0], out var result) && ulong.TryParse(array2[1], out var result2))
			{
				dictionary[result] = result2;
			}
		}
		return dictionary;
	}

	private static List<DataItem> DataItems(string text, (int OpenEnd, int CloseStart) section)
	{
		List<DataItem> list = new List<DataItem>();
		var (num, _) = section;
		while (true)
		{
			int num2 = text.IndexOf("<Item>", num, section.CloseStart - num, StringComparison.OrdinalIgnoreCase);
			if (num2 < 0)
			{
				break;
			}
			int num3 = text.IndexOf("</Item>", num2, section.CloseStart - num2, StringComparison.OrdinalIgnoreCase);
			if (num3 < 0)
			{
				break;
			}
			int num4 = num3 + "</Item>".Length;
			string text2 = text.Substring(num2, num4 - num2);
			Match match = FilenameRx.Match(text2);
			if (match.Success && text2.IndexOf("<Item>", 6, StringComparison.OrdinalIgnoreCase) < 0)
			{
				list.Add(new DataItem(match.Groups["v"].Value, FileTypeRx.Match(text2).Groups["v"].Value, text2, num2, num4));
			}
			num = num4;
		}
		return list;
	}

	private static (int OpenEnd, int CloseStart)? Section(string text, string tag)
	{
		Match match = Regex.Match(text, "<" + tag + "\\s*>", RegexOptions.IgnoreCase);
		if (!match.Success)
		{
			return null;
		}
		int num = text.IndexOf("</" + tag + ">", match.Index, StringComparison.OrdinalIgnoreCase);
		if (num >= 0)
		{
			return (match.Index + match.Length, num);
		}
		return null;
	}

	private static (int Start, int End) SetExtent(string text, int nameIndex)
	{
		Match match = SetNameRx.Match(text, nameIndex + 1);
		int num = (match.Success ? match.Index : (-1));
		int num2 = text.IndexOf("</contentChangeSets>", nameIndex, StringComparison.OrdinalIgnoreCase);
		int num3;
		if (num >= 0)
		{
			num3 = num;
		}
		else
		{
			num3 = ((num2 >= 0) ? num2 : text.Length);
		}
		if (num2 >= 0 && num2 < num3)
		{
			num3 = num2;
		}
		return (Start: nameIndex, End: num3);
	}

	private static ListPos? ListExtent(string text, (int Start, int End) set, string list)
	{
		Match match = new Regex("<" + list + "\\s*(?<self>/)?>", RegexOptions.IgnoreCase).Match(text, set.Start, set.End - set.Start);
		if (!match.Success)
		{
			return null;
		}
		if (match.Groups["self"].Success)
		{
			return new ListPos(match.Index, match.Index + match.Length, match.Index + match.Length, SelfClosed: true);
		}
		int num = text.IndexOf("</" + list + ">", match.Index, set.End - match.Index, StringComparison.OrdinalIgnoreCase);
		if (num >= 0)
		{
			return new ListPos(match.Index, match.Index + match.Length, num, SelfClosed: false);
		}
		return null;
	}

	private static bool IsPatchRpf(DataItem item, out string rel)
	{
		rel = "";
		if (!item.FileType.Equals("RPF_FILE", StringComparison.OrdinalIgnoreCase) || IsPlatform(item.Filename))
		{
			return false;
		}
		string text = DeviceRel(item.Filename);
		if (text == null || !text.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		rel = text;
		return true;
	}

	private static bool IsPlatform(string v)
	{
		return v.TrimStart().StartsWith("platform:/", StringComparison.OrdinalIgnoreCase);
	}

	private static string? DeviceRel(string v)
	{
		int num = v.IndexOf(":/", StringComparison.Ordinal);
		if (num <= 0)
		{
			return null;
		}
		return v.Substring(num + 2).Trim().Replace('\\', '/')
			.TrimStart('/')
			.Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase);
	}

	private static string Norm(string v)
	{
		return v.Trim().Replace('\\', '/').ToLowerInvariant();
	}

	private static int LineStart(string text, int pos)
	{
		int num = text.LastIndexOf('\n', Math.Max(0, pos - 1));
		if (num >= 0)
		{
			return num + 1;
		}
		return 0;
	}

	private static string IndentAt(string text, int pos)
	{
		int num = LineStart(text, pos);
		int i;
		for (i = num; i < pos && (text[i] == ' ' || text[i] == '\t'); i++)
		{
		}
		return text.Substring(num, i - num);
	}

	private static bool Exists(IArchiveDirectory pack, string rel)
	{
		string[] array = rel.Split('/', StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = pack;
		for (int i = 0; i < array.Length - 1; i++)
		{
			if (archiveDirectory == null)
			{
				break;
			}
			archiveDirectory = Descend(archiveDirectory, array[i]);
		}
		return FileIn(archiveDirectory, array[^1]) != null;
	}

	private static (string Text, bool Bom) Decode(byte[] b)
	{
		bool flag = b.Length >= 3 && b[0] == 239 && b[1] == 187 && b[2] == 191;
		return (Text: Encoding.UTF8.GetString(b, flag ? 3 : 0, b.Length - (flag ? 3 : 0)), Bom: flag);
	}

	private static byte[] Encode(string text, bool bom)
	{
		byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text);
		if (!bom)
		{
			return bytes;
		}
		return new byte[3] { 239, 187, 191 }.Concat(bytes).ToArray();
	}

	private static IArchiveDirectory? Descend(IArchiveDirectory? dir, string name)
	{
		return dir?.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
	}

	private static IArchiveFile? FileIn(IArchiveDirectory? dir, string name)
	{
		return dir?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
	}
}
