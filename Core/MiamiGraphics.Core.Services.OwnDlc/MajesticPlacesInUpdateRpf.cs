using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Services.Vegetation.Dlc;
using RageLib.Archives;

namespace MiamiGraphics.Core.Services.OwnDlc;

public static class MajesticPlacesInUpdateRpf
{
	public static readonly string[] LaterFolders = new string[2] { "miami_mapping", "miami_billboards" };

	private static readonly string[] CdImagesDir = new string[3] { "x64", "models", "cdimages" };

	public static IReadOnlyList<OwnDlcPack> RetiredPacks { get; } = new OwnDlcPack[2]
	{
		OwnDlcWriter.Majestic,
		OwnDlcWriter.MajesticLate
	};

	public static bool Apply(IArchiveDirectory root, IReadOnlyList<MajesticPlaceArchives> place, IEnumerable<(string Folder, string TxdFile)> drop)
	{
		bool flag = false;
		foreach (OwnDlcPack retiredPack in RetiredPacks)
		{
			flag |= DlcListEditor.SetItem(root, retiredPack.DlcListItem, on: false);
		}
		HashSet<string> hashSet = new HashSet<string>(place.Select((MajesticPlaceArchives p) => p.Folder), StringComparer.OrdinalIgnoreCase);
		foreach (var (text, file) in drop.Distinct())
		{
			if (!hashSet.Contains(text))
			{
				flag |= OverlayPackService.DropFolder(root, text);
				flag |= CdImagesFileService.Drop(root, file);
			}
		}
		foreach (MajesticPlaceArchives item in place)
		{
			flag |= OverlayPackService.DropFolder(root, item.Folder, (item.Main == null) ? null : new string[1] { item.File });
			flag = ((!(item.Main == null)) ? (flag | PutFile(root, new string[1] { item.Folder }, item.File, ReadBytes(item.Main))) : (flag | Unregister(root, OverlayPackService.RelPath(item.Folder, item.File))));
			flag = ((!(item.Txds == null)) ? (flag | PutFile(root, CdImagesDir, item.TxdFile, ReadBytes(item.Txds))) : (flag | CdImagesFileService.Drop(root, item.TxdFile)));
		}
		return flag | Register(root, place);
	}

	public static (List<T> Fit, List<T> Skipped) TakeThatFits<T>(long updateRpfLength, IEnumerable<T> items, Func<T, long> bytes)
	{
		List<T> list = new List<T>();
		List<T> list2 = new List<T>();
		long num = 0L;
		foreach (T item in items)
		{
			long num2 = (Math.Max(0L, bytes(item)) + 511) / 512 * 512;
			if (UpdateRpfLimits.FitsAppended(updateRpfLength, num + num2))
			{
				list.Add(item);
				num += num2;
			}
			else
			{
				list2.Add(item);
			}
		}
		return (Fit: list, Skipped: list2);
	}

	public static byte[] ReadBytes(OwnDlcPart p)
	{
		if (p.SealedPath == null)
		{
			return p.Sealed;
		}
		if (!p.IsRange)
		{
			return File.ReadAllBytes(p.SealedPath);
		}
		using FileStream fileStream = new FileStream(p.SealedPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		fileStream.Position = p.SealedOffset;
		byte[] array = new byte[p.SealedLength];
		fileStream.ReadExactly(array);
		return array;
	}

	public static bool IsPlaced(IArchiveDirectory root, string folder, string file, string? txdFile = null)
	{
		XDocument xDocument = ReadContent(root);
		if (xDocument == null)
		{
			return false;
		}
		List<string> items = xDocument.Root?.Element("dataFiles")?.Elements("Item").Select((XElement it) => Update2Places.RelPath(it.Element("filename")?.Value)).ToList() ?? new List<string>();
		if (!Stands(new string[1] { folder }, file))
		{
			if (txdFile != null)
			{
				return Stands(CdImagesDir, txdFile);
			}
			return false;
		}
		return true;
		bool Stands(IReadOnlyList<string> dir, string name)
		{
			if (items.Any((string r) => string.Equals(r, OverlayPackService.RelPath(string.Join("/", dir), name), StringComparison.OrdinalIgnoreCase)))
			{
				return FindDir(root, dir, create: false)?.GetFiles().Any((IArchiveFile f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? false;
			}
			return false;
		}
	}

	private static bool Register(IArchiveDirectory root, IReadOnlyList<MajesticPlaceArchives> place)
	{
		IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) ?? throw UpdateRpfContentXml.Missing(root);
		byte[] array = ZalazyService.ReadEntryDecoded(archiveFile);
		XDocument xDocument = XDocument.Parse(ZalazyService.DecodeText(array));
		string text = string.Join("/", CdImagesDir);
		new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (MajesticPlaceArchives item in place)
		{
			string rel = OverlayPackService.RelPath(item.Folder, item.File);
			OverlayPackService.RemoveEntries(xDocument, rel);
			OverlayPackService.RemoveInner(xDocument, rel);
			OverlayPackService.RemoveEntries(xDocument, OverlayPackService.RelPath(text, item.TxdFile));
		}
		XElement xElement = xDocument.Root ?? throw new InvalidDataException("content.xml has no root.");
		int num = xElement.Element("dataFiles")?.Elements("Item").Count() ?? 0;
		int num2 = ZalazyService.FindTargetFilesToEnable(xElement, createMissing: false)?.Elements("Item").Count() ?? 0;
		foreach (MajesticPlaceArchives item2 in place)
		{
			if (item2.Main != null)
			{
				string device = UpdatePair.DeviceFor(root, item2.Folder);
				OverlayPackService.AddEntries(xDocument, item2.Folder, item2.File, device);
				foreach (string item3 in item2.Main.Ytyps.Where((string y) => !string.IsNullOrWhiteSpace(y)).Distinct(StringComparer.OrdinalIgnoreCase))
				{
					OverlayPackService.AddItypEntries(xDocument, item2.Folder, item2.File, item3, device);
				}
			}
			if (item2.Txds != null)
			{
				OverlayPackService.AddEntries(xDocument, text, item2.TxdFile, UpdatePair.DeviceFor(root, text));
			}
		}
		MoveBeforeLater(xElement.Element("dataFiles"), num, (XElement it) => it.Element("filename")?.Value);
		MoveBeforeLater(ZalazyService.FindTargetFilesToEnable(xElement, createMissing: false), num2, (XElement it) => it.Value);
		byte[] array2 = ZalazyService.SerializeXml(xDocument);
		if (array != null && array.AsSpan().SequenceEqual(array2))
		{
			return false;
		}
		IArchiveBinaryFile obj = (archiveFile as IArchiveBinaryFile) ?? throw new InvalidDataException("content.xml в update.rpf не бинарная запись.");
		obj.Import(new MemoryStream(array2));
		obj.IsCompressed = false;
		obj.IsEncrypted = false;
		obj.UncompressedSize = (uint)array2.Length;
		return true;
	}

	private static void MoveBeforeLater(XElement? list, int from, Func<XElement, string?> pathOf)
	{
		if (list == null)
		{
			return;
		}
		List<XElement> list2 = list.Elements("Item").ToList();
		if (from >= list2.Count)
		{
			return;
		}
		List<XElement> list3 = list2.Skip(from).ToList();
		XElement xElement = list2.Take(from).FirstOrDefault((XElement it) =>
		{
			string rel = Update2Places.RelPath(pathOf(it));
			return rel != null && LaterFolders.Any((string f) => rel.StartsWith(f + "/", StringComparison.OrdinalIgnoreCase));
		});
		if (xElement == null)
		{
			return;
		}
		foreach (XElement item in list3)
		{
			item.Remove();
		}
		foreach (XElement item2 in list3)
		{
			xElement.AddBeforeSelf(item2);
		}
	}

	private static bool Unregister(IArchiveDirectory root, string rel)
	{
		IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (!(archiveFile is IArchiveBinaryFile archiveBinaryFile))
		{
			return false;
		}
		byte[] array = ZalazyService.ReadEntryDecoded(archiveFile);
		XDocument doc = XDocument.Parse(ZalazyService.DecodeText(array));
		OverlayPackService.RemoveEntries(doc, rel);
		OverlayPackService.RemoveInner(doc, rel);
		byte[] array2 = ZalazyService.SerializeXml(doc);
		if (array != null && array.AsSpan().SequenceEqual(array2))
		{
			return false;
		}
		archiveBinaryFile.Import(new MemoryStream(array2));
		archiveBinaryFile.IsCompressed = false;
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.UncompressedSize = (uint)array2.Length;
		return true;
	}

	private static bool PutFile(IArchiveDirectory root, IReadOnlyList<string> dirPath, string file, byte[] bytes)
	{
		IArchiveDirectory archiveDirectory = FindDir(root, dirPath, create: true);
		IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(file, StringComparison.OrdinalIgnoreCase));
		if (archiveFile != null)
		{
			byte[] array = ZalazyService.ReadEntryDecoded(archiveFile);
			if (array != null && array.AsSpan().SequenceEqual(bytes))
			{
				return false;
			}
		}
		IArchiveBinaryFile obj = (archiveFile as IArchiveBinaryFile) ?? archiveDirectory.CreateBinaryFile();
		obj.Name = file;
		obj.Import(new MemoryStream(bytes));
		obj.IsCompressed = false;
		obj.IsEncrypted = false;
		obj.UncompressedSize = (uint)bytes.Length;
		return true;
	}

	private static IArchiveDirectory? FindDir(IArchiveDirectory root, IReadOnlyList<string> path, bool create)
	{
		IArchiveDirectory archiveDirectory = root;
		foreach (string part in path)
		{
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 == null)
			{
				if (!create)
				{
					return null;
				}
				archiveDirectory2 = archiveDirectory.CreateDirectory();
				archiveDirectory2.Name = part;
			}
			archiveDirectory = archiveDirectory2;
		}
		return archiveDirectory;
	}

	private static XDocument? ReadContent(IArchiveDirectory root)
	{
		IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile != null)
		{
			return XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile)));
		}
		return null;
	}
}
