using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MiamiGraphics.Core.Services.OwnDlc;
using MiamiGraphics.Core.Services.Vegetation.Dlc;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Billboards;

public static class BillboardInstaller
{
	public const string Folder = "miami_billboards";

	public const string OverlayFile = "miami_billboards.rpf";

	public const string TxdsFile = "miami_billboards_txds.rpf";

	private const string CdImages = "x64/models/cdimages";

	internal static Func<byte[], string, byte[]>? SealOverride;

	public static byte[] Seal(byte[] open, string fileName)
	{
		ArgumentNullException.ThrowIfNull(open, "open");
		Func<byte[], string, byte[]> sealOverride = SealOverride;
		if (sealOverride != null)
		{
			return sealOverride(open, fileName);
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_billboards_ng_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Path.Combine(text, fileName);
			File.WriteAllBytes(text2, open);
			if (!PatchCustomizationSupport.NormalizeArchiveEncryptionToNG(text2))
			{
				throw new InvalidOperationException(fileName + ": архив не зашифровался под игру (ArchiveFix).");
			}
			return File.ReadAllBytes(text2);
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	public static BillboardPacks SealAll(BillboardPacks p)
	{
		ArgumentNullException.ThrowIfNull(p, "p");
		if (p.Sealed)
		{
			return p;
		}
		return new BillboardPacks
		{
			Overlay = ((p.Overlay == null) ? null : Seal(p.Overlay, "miami_billboards.rpf")),
			Txds = ((p.Txds == null) ? null : Seal(p.Txds, "miami_billboards_txds.rpf")),
			DlcPatches = p.DlcPatches.Select((BbDlcPatchPack d) => new BbDlcPatchPack(d.Dlc, d.Rel, Seal(d.Open, d.Rel.Split('/').Last()))).ToList(),
			OverlayFiles = p.OverlayFiles.ToList(),
			TxdFiles = p.TxdFiles.ToList(),
			Sealed = true
		};
	}

	public static string BackupPath(string backupDir, string dlc, string rel)
	{
		return Path.Combine(new string[2]
		{
			backupDir,
			dlc.ToLowerInvariant()
		}.Concat(rel.ToLowerInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries)).ToArray());
	}

	public static BillboardInstallJournal Write(string updateRpf, BillboardPacks packs, BillboardInstallJournal? previous, string backupDir, bool overlayInUpdateRpf = true)
	{
		ArgumentNullException.ThrowIfNull(packs, "packs");
		if (!File.Exists(updateRpf))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpf);
		}
		BillboardPacks billboardPacks = SealAll(packs);
		BillboardInstallJournal billboardInstallJournal = new BillboardInstallJournal();
		Dictionary<string, BbDlcPatchRecord> prev = (from r in previous?.DlcPatches ?? new List<BbDlcPatchRecord>()
			group r by Key(r.Dlc, r.Rel)).ToDictionary((IGrouping<string, BbDlcPatchRecord> g) => g.Key, (IGrouping<string, BbDlcPatchRecord> g) => g.First(), StringComparer.OrdinalIgnoreCase);
		Dictionary<string, BbDlcPatchPack> dictionary = (from d in billboardPacks.DlcPatches
			group d by Key(d.Dlc, d.Rel)).ToDictionary((IGrouping<string, BbDlcPatchPack> g) => g.Key, (IGrouping<string, BbDlcPatchPack> g) => g.First(), StringComparer.OrdinalIgnoreCase);
		Dictionary<string, byte[]> dictionary2 = ReadDlcPatchFiles(updateRpf, from d in dictionary.Values
			where !prev.ContainsKey(Key(d.Dlc, d.Rel))
			select (Dlc: d.Dlc, Rel: d.Rel));
		Dictionary<string, List<(string Rel, byte[]? Bytes)>> perDlc = new Dictionary<string, List<(string, byte[])>>(StringComparer.OrdinalIgnoreCase);
		string key;
		foreach (KeyValuePair<string, BbDlcPatchPack> item in dictionary)
		{
			item.Deconstruct(out key, out var value);
			string key2 = key;
			BbDlcPatchPack bbDlcPatchPack = value;
			bool hadOriginal = prev.TryGetValue(key2, out var value2) && value2.HadOriginal;
			if ((object)value2 == null && dictionary2.TryGetValue(key2, out var value3))
			{
				string path = BackupPath(backupDir, bbDlcPatchPack.Dlc, bbDlcPatchPack.Rel);
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				File.WriteAllBytes(path, value3);
				hadOriginal = true;
			}
			Put(bbDlcPatchPack.Dlc, bbDlcPatchPack.Rel, bbDlcPatchPack.Open);
			billboardInstallJournal.DlcPatches.Add(new BbDlcPatchRecord(bbDlcPatchPack.Dlc.ToLowerInvariant(), bbDlcPatchPack.Rel.ToLowerInvariant(), hadOriginal));
		}
		foreach (KeyValuePair<string, BbDlcPatchRecord> item2 in prev)
		{
			item2.Deconstruct(out key, out var value4);
			string key3 = key;
			BbDlcPatchRecord bbDlcPatchRecord = value4;
			if (!dictionary.ContainsKey(key3))
			{
				string path2 = BackupPath(backupDir, bbDlcPatchRecord.Dlc, bbDlcPatchRecord.Rel);
				if (bbDlcPatchRecord.HadOriginal && File.Exists(path2))
				{
					Put(bbDlcPatchRecord.Dlc, bbDlcPatchRecord.Rel, File.ReadAllBytes(path2));
				}
				else
				{
					Put(bbDlcPatchRecord.Dlc, bbDlcPatchRecord.Rel, null);
				}
			}
		}
		if (!overlayInUpdateRpf)
		{
			if (OverlayPackService.IsApplied(updateRpf, "miami_billboards", "miami_billboards.rpf") || (previous != null && !previous.OverlayInDlc && previous.OverlayFiles.Count > 0))
			{
				OverlayPackService.Set(updateRpf, "miami_billboards", "miami_billboards.rpf", null, Array.Empty<string>(), last: false);
			}
			billboardInstallJournal.OverlayFiles = ((billboardPacks.Overlay != null) ? billboardPacks.OverlayFiles.ToList() : new List<string>());
			billboardInstallJournal.OverlayInDlc = billboardPacks.Overlay != null;
		}
		else if (billboardPacks.Overlay != null)
		{
			OverlayPackService.Set(updateRpf, "miami_billboards", "miami_billboards.rpf", billboardPacks.Overlay, Array.Empty<string>(), last: true);
			billboardInstallJournal.OverlayFiles = billboardPacks.OverlayFiles.ToList();
		}
		else
		{
			List<string> list = previous?.OverlayFiles;
			if ((list != null && list.Count > 0) || OverlayPackService.IsApplied(updateRpf, "miami_billboards", "miami_billboards.rpf"))
			{
				OverlayPackService.Set(updateRpf, "miami_billboards", "miami_billboards.rpf", null, Array.Empty<string>(), last: false);
			}
		}
		CdImagesFileService.Set(updateRpf, "miami_billboards_txds.rpf", billboardPacks.Txds);
		if (billboardPacks.Txds != null)
		{
			billboardInstallJournal.TxdFiles = billboardPacks.TxdFiles.ToList();
		}
		foreach (KeyValuePair<string, List<(string, byte[])>> item3 in perDlc)
		{
			item3.Deconstruct(out key, out var value5);
			string dlc = key;
			List<(string, byte[])> files = value5;
			DlcPatchService.SetMany(updateRpf, dlc, files);
		}
		return billboardInstallJournal;
		void Put(string key4, string rel, byte[]? bytes)
		{
			if (!perDlc.TryGetValue(key4, out List<(string, byte[])> value6))
			{
				value6 = (perDlc[key4] = new List<(string, byte[])>());
			}
			value6.Add((rel, bytes));
		}
	}

	public static void Remove(string updateRpf, BillboardInstallJournal? journal, string backupDir)
	{
		if (!File.Exists(updateRpf))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpf);
		}
		OverlayPackService.Set(updateRpf, "miami_billboards", "miami_billboards.rpf", null, Array.Empty<string>(), last: false);
		CdImagesFileService.Set(updateRpf, "miami_billboards_txds.rpf", null);
		Dictionary<string, List<(string, byte[])>> dictionary = new Dictionary<string, List<(string, byte[])>>(StringComparer.OrdinalIgnoreCase);
		foreach (BbDlcPatchRecord item2 in journal?.DlcPatches ?? new List<BbDlcPatchRecord>())
		{
			string path = BackupPath(backupDir, item2.Dlc, item2.Rel);
			byte[] item = ((item2.HadOriginal && File.Exists(path)) ? File.ReadAllBytes(path) : null);
			if (!dictionary.TryGetValue(item2.Dlc, out var value))
			{
				value = (dictionary[item2.Dlc] = new List<(string, byte[])>());
			}
			value.Add((item2.Rel, item));
		}
		foreach (var (dlc, files) in dictionary)
		{
			DlcPatchService.SetMany(updateRpf, dlc, files);
		}
	}

	public static void PruneBackups(string backupDir, BillboardInstallJournal? journal)
	{
		if (!Directory.Exists(backupDir))
		{
			return;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (BbDlcPatchRecord item in journal?.DlcPatches ?? new List<BbDlcPatchRecord>())
		{
			if (item.HadOriginal)
			{
				hashSet.Add(Path.GetFullPath(BackupPath(backupDir, item.Dlc, item.Rel)));
			}
		}
		if (hashSet.Count == 0)
		{
			try
			{
				Directory.Delete(backupDir, recursive: true);
				return;
			}
			catch
			{
				return;
			}
		}
		foreach (string item2 in Directory.EnumerateFiles(backupDir, "*", SearchOption.AllDirectories).ToList())
		{
			if (!hashSet.Contains(Path.GetFullPath(item2)))
			{
				TryDelete(item2);
			}
		}
		foreach (string item3 in (from d in Directory.EnumerateDirectories(backupDir, "*", SearchOption.AllDirectories)
			orderby d.Length descending
			select d).ToList())
		{
			try
			{
				if (!Directory.EnumerateFileSystemEntries(item3).Any())
				{
					Directory.Delete(item3);
				}
			}
			catch
			{
			}
		}
	}

	public static bool? TryIsApplied(string updateRpf, BillboardInstallJournal? journal = null)
	{
		if (!File.Exists(updateRpf))
		{
			return false;
		}
		FileStream fileStream;
		try
		{
			fileStream = new FileStream(updateRpf, FileMode.Open, FileAccess.Read, FileShare.Read);
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			return null;
		}
		using (fileStream)
		{
			try
			{
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpf);
				rageArchiveWrapper.Root.GetFiles().Count();
			}
			catch
			{
				return null;
			}
			return IsApplied(updateRpf, journal);
		}
	}

	public static bool IsApplied(string updateRpf, BillboardInstallJournal? journal = null)
	{
		if (!File.Exists(updateRpf))
		{
			return false;
		}
		if (OverlayPackService.IsApplied(updateRpf, "miami_billboards", "miami_billboards.rpf"))
		{
			return true;
		}
		if (OverlayDlcApplied(updateRpf))
		{
			return true;
		}
		if (TxdsApplied(updateRpf))
		{
			return true;
		}
		foreach (BbDlcPatchRecord item in journal?.DlcPatches ?? new List<BbDlcPatchRecord>())
		{
			if (DlcPatchService.IsApplied(updateRpf, item.Dlc, item.Rel))
			{
				return true;
			}
		}
		return false;
	}

	public static bool OverlayDlcApplied(string updateRpf)
	{
		string directoryName = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(updateRpf)));
		if (string.IsNullOrEmpty(directoryName))
		{
			return false;
		}
		OwnDlcPack billboards = OwnDlcWriter.Billboards;
		if (File.Exists(billboards.DlcRpfPath(directoryName)))
		{
			return DlcListEditor.HasItem(updateRpf, billboards.DlcListItem) == true;
		}
		return false;
	}

	public static IReadOnlyList<string> OwnPaths(BillboardInstallJournal? j)
	{
		List<string> list = new List<string>
		{
			"miami_billboards/",
			"x64/models/cdimages/miami_billboards_txds.rpf".ToLowerInvariant()
		};
		foreach (BbDlcPatchRecord item in j?.DlcPatches ?? new List<BbDlcPatchRecord>())
		{
			list.Add(("dlc_patch/" + item.Dlc + "/" + item.Rel).ToLowerInvariant());
		}
		return list;
	}

	private static string Key(string dlc, string rel)
	{
		return (dlc + "|" + rel).ToLowerInvariant();
	}

	private static void TryDelete(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch
		{
		}
	}

	private static bool TxdsApplied(string updateRpf)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpf);
			IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return false;
			}
			XDocument xDocument = XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile)));
			string rel = "x64/models/cdimages/miami_billboards_txds.rpf".ToLowerInvariant();
			if (xDocument.Root?.Element("dataFiles")?.Elements("Item").Any((XElement it) => string.Equals(ZalazyService.UpdateRelPath(it.Element("filename")?.Value), rel, StringComparison.OrdinalIgnoreCase)) != true)
			{
				return false;
			}
			IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root;
			string[] array = "x64/models/cdimages".Split('/');
			foreach (string part in array)
			{
				archiveDirectory = archiveDirectory?.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
				if (archiveDirectory == null)
				{
					return false;
				}
			}
			return archiveDirectory.GetFiles().Any((IArchiveFile f) => f.Name.Equals("miami_billboards_txds.rpf", StringComparison.OrdinalIgnoreCase));
		}
		catch
		{
			return false;
		}
	}

	private static Dictionary<string, byte[]> ReadDlcPatchFiles(string updateRpf, IEnumerable<(string Dlc, string Rel)> items)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		List<(string, string)> list = items.ToList();
		if (list.Count == 0)
		{
			return dictionary;
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpf);
		foreach (var item3 in list)
		{
			string item = item3.Item1;
			string item2 = item3.Item2;
			string[] parts = new string[2] { "dlc_patch", item }.Concat(item2.Split('/', StringSplitOptions.RemoveEmptyEntries)).ToArray();
			IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root;
			int i;
			for (i = 0; i < parts.Length - 1; i++)
			{
				if (archiveDirectory == null)
				{
					break;
				}
				archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			}
			IArchiveFile archiveFile = archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
			if (archiveFile != null)
			{
				dictionary[Key(item, item2)] = ZalazyService.ReadEntryDecoded(archiveFile);
			}
		}
		return dictionary;
	}
}
