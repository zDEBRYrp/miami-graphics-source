using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MiamiGraphics.Core.Injector;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class OverlayPackService
{
	public sealed record OrderedPack(string File, byte[] Bytes, IReadOnlyCollection<string> Ytyps);

	private const string TargetChangeSet = "CCS_TITLE_UPDATE_STREAMING";

	internal static string RelPath(string folder, string file)
	{
		return (folder + "/" + file).ToLowerInvariant();
	}

	private static string EnableItem(string folder, string file, string device = "update:/")
	{
		return device + folder + "/" + file;
	}

	private static bool OnDevice(string? value, string device)
	{
		return Update2Places.IsUpdate2Value(value) == (device == "update2:/");
	}

	private static void Retarget(XElement root, string rel, string path)
	{
		foreach (XElement item in root.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			XElement xElement = item.Element("filename");
			if (xElement != null && IsPath(xElement.Value, rel) && !string.Equals(xElement.Value.Trim(), path, StringComparison.OrdinalIgnoreCase))
			{
				xElement.Value = path;
			}
		}
		foreach (XElement item2 in root.Descendants("filesToEnable").SelectMany((XElement f) => f.Elements("Item")))
		{
			if (IsPath(item2.Value, rel) && !string.Equals(item2.Value.Trim(), path, StringComparison.OrdinalIgnoreCase))
			{
				item2.Value = path;
			}
		}
	}

	public static void Set(string updateRpfPath, string folder, string file, byte[]? bytes, string? itypInPack = null, Action<IArchiveDirectory>? inside = null)
	{
		Set(updateRpfPath, folder, file, bytes, string.IsNullOrWhiteSpace(itypInPack) ? Array.Empty<string>() : new string[1] { itypInPack }, last: false, inside);
	}

	public static void Set(string updateRpfPath, string folder, string file, byte[]? bytes, IReadOnlyCollection<string> itypsInPack, bool last, Action<IArchiveDirectory>? inside = null, string? before = null)
	{
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		SetOn(rageArchiveWrapper.Root, folder, file, bytes, itypsInPack, last, before);
		inside?.Invoke(rageArchiveWrapper.Root);
		rageArchiveWrapper.Flush();
	}

	public static void SetOn(IArchiveDirectory root, string folder, string file, byte[]? bytes, IReadOnlyCollection<string> itypsInPack, bool last, string? before = null)
	{
		IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) ?? throw UpdateRpfContentXml.Missing(root);
		XDocument doc = XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile)));
		string device = UpdatePair.DeviceFor(root, folder);
		if (bytes != null && !last && before != null && !before.Equals(file, StringComparison.OrdinalIgnoreCase))
		{
			InsertBefore(doc, folder, file, before, device);
		}
		ApplyEntries(doc, folder, file, bytes != null, itypsInPack, last, device);
		if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
		{
			byte[] array = ZalazyService.SerializeXml(doc);
			if (!StoredAs(archiveFile, array))
			{
				archiveBinaryFile.Import(new MemoryStream(array));
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.UncompressedSize = (uint)array.Length;
			}
		}
		IArchiveDirectory archiveDirectory = FindDir(root, folder, bytes != null);
		if (archiveDirectory == null)
		{
			return;
		}
		IArchiveFile archiveFile2 = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(file, StringComparison.OrdinalIgnoreCase));
		if (bytes != null && archiveFile2 != null && StoredAs(archiveFile2, bytes))
		{
			return;
		}
		if (bytes != null)
		{
			IArchiveBinaryFile obj = (archiveFile2 as IArchiveBinaryFile) ?? archiveDirectory.CreateBinaryFile();
			obj.Name = file;
			obj.Import(new MemoryStream(bytes));
			obj.IsCompressed = false;
			obj.IsEncrypted = false;
			obj.UncompressedSize = (uint)bytes.Length;
		}
		else if (archiveFile2 != null)
		{
			try
			{
				archiveDirectory.DeleteFile(archiveFile2);
			}
			catch
			{
			}
		}
	}

	internal static bool StoredAs(IArchiveFile existing, byte[] bytes)
	{
		if (existing is IArchiveBinaryFile { IsCompressed: false, IsEncrypted: false } archiveBinaryFile && archiveBinaryFile.Size == bytes.Length)
		{
			byte[] array = ZalazyService.ReadEntryDecoded(existing);
			if (array != null)
			{
				return array.AsSpan().SequenceEqual(bytes);
			}
		}
		return false;
	}

	public static bool IsSame(IArchiveDirectory root, string folder, string file, byte[] bytes, IReadOnlyCollection<string>? itypsInPack = null)
	{
		IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile == null)
		{
			return false;
		}
		XDocument xDocument = XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile)));
		List<XElement> items = xDocument.Root?.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>();
		string device = UpdatePair.DeviceFor(root, folder);
		string text = RelPath(folder, file);
		if (!Registered(text))
		{
			return false;
		}
		foreach (string item in itypsInPack ?? Array.Empty<string>())
		{
			if (!string.IsNullOrWhiteSpace(item) && !Registered((text + "/" + item).ToLowerInvariant()))
			{
				return false;
			}
		}
		IArchiveDirectory archiveDirectory = FindDir(root, folder, createMissing: false);
		if (device == "update2:/" && archiveDirectory is SplitDir splitDir && !splitDir.HasOnUpdate2(file))
		{
			return false;
		}
		IArchiveFile archiveFile2 = archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(file, StringComparison.OrdinalIgnoreCase));
		if (archiveFile2 == null)
		{
			return false;
		}
		byte[] array = ZalazyService.ReadEntryDecoded(archiveFile2);
		if (array != null)
		{
			return array.AsSpan().SequenceEqual(bytes);
		}
		return false;
		bool Registered(string rel)
		{
			return items.Any((XElement it) => IsPath(it.Element("filename")?.Value, rel) && OnDevice(it.Element("filename")?.Value, device));
		}
	}

	public static bool? IsSame(string updateRpfPath, string folder, string file, byte[] bytes, IReadOnlyCollection<string>? itypsInPack = null)
	{
		try
		{
			using UpdatePair updatePair = UpdatePair.OpenRead(updateRpfPath);
			return IsSame(updatePair.Root, folder, file, bytes, itypsInPack);
		}
		catch
		{
			return null;
		}
	}

	internal static List<string> RegisteredOrder(XDocument doc, string folder)
	{
		string text = folder.Replace('\\', '/').Trim('/').ToLowerInvariant() + "/";
		List<string> list = new List<string>();
		foreach (XElement item in doc.Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			string text2 = Update2Places.RelPath(item.Element("filename")?.Value);
			if (text2 != null && text2.StartsWith(text, StringComparison.OrdinalIgnoreCase))
			{
				string text3 = text2;
				int length = text.Length;
				string text4 = text3.Substring(length, text3.Length - length);
				if (text4.Length != 0 && !text4.Contains('/') && !list.Contains(text4, StringComparer.OrdinalIgnoreCase))
				{
					list.Add(text4);
				}
			}
		}
		return list;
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

	public static int FirstStale(IArchiveDirectory root, string folder, IReadOnlyList<OrderedPack> wanted)
	{
		XDocument xDocument = ReadContent(root);
		if (xDocument == null)
		{
			return 0;
		}
		HashSet<string> hashSet = new HashSet<string>(wanted.Select((OrderedPack w) => w.File), StringComparer.OrdinalIgnoreCase);
		List<string> list = RegisteredOrder(xDocument, folder).Where(hashSet.Contains).ToList();
		for (int num = 0; num < wanted.Count; num++)
		{
			if (num >= list.Count || !list[num].Equals(wanted[num].File, StringComparison.OrdinalIgnoreCase))
			{
				return num;
			}
			if (!IsSame(root, folder, wanted[num].File, wanted[num].Bytes, wanted[num].Ytyps))
			{
				return num;
			}
		}
		return wanted.Count;
	}

	public static int? FirstStale(string updateRpfPath, string folder, IReadOnlyList<OrderedPack> wanted)
	{
		try
		{
			using UpdatePair updatePair = UpdatePair.OpenRead(updateRpfPath);
			return FirstStale(updatePair.Root, folder, wanted);
		}
		catch
		{
			return null;
		}
	}

	public static int SetInOrder(IArchiveDirectory root, string folder, IReadOnlyList<OrderedPack> wanted)
	{
		int num = FirstStale(root, folder, wanted);
		int num2 = 0;
		for (int i = num; i < wanted.Count; i++)
		{
			OrderedPack orderedPack = wanted[i];
			if (IsSame(root, folder, orderedPack.File, orderedPack.Bytes, orderedPack.Ytyps))
			{
				MoveLast(root, folder, orderedPack.File);
			}
			else
			{
				SetOn(root, folder, orderedPack.File, orderedPack.Bytes, orderedPack.Ytyps, last: true);
			}
			num2++;
		}
		return num2;
	}

	public static bool MoveLast(IArchiveDirectory root, string folder, string file)
	{
		IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (!(archiveFile is IArchiveBinaryFile archiveBinaryFile))
		{
			return false;
		}
		XDocument xDocument = XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile)));
		string rel = RelPath(folder, file);
		XElement xElement = xDocument.Root?.Element("dataFiles");
		List<XElement> list = xElement?.Elements("Item").Where((XElement it) => Ours(it.Element("filename")?.Value)).ToList() ?? new List<XElement>();
		if (list.Count == 0)
		{
			return false;
		}
		foreach (XElement item in list)
		{
			item.Remove();
		}
		foreach (XElement item2 in list)
		{
			xElement.Add(item2);
		}
		foreach (XElement item3 in xDocument.Root.Descendants("filesToEnable").ToList())
		{
			List<XElement> list2 = (from i in item3.Elements("Item")
				where Ours(i.Value)
				select i).ToList();
			foreach (XElement item4 in list2)
			{
				item4.Remove();
			}
			foreach (XElement item5 in list2)
			{
				item3.Add(item5);
			}
		}
		byte[] array = ZalazyService.SerializeXml(xDocument);
		archiveBinaryFile.Import(new MemoryStream(array));
		archiveBinaryFile.IsCompressed = false;
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.UncompressedSize = (uint)array.Length;
		return true;
		bool Ours(string? v)
		{
			string text = Update2Places.RelPath(v);
			if (text != null)
			{
				if (!text.Equals(rel, StringComparison.OrdinalIgnoreCase))
				{
					return text.StartsWith(rel + "/", StringComparison.OrdinalIgnoreCase);
				}
				return true;
			}
			return false;
		}
	}

	internal static void InsertBefore(XDocument doc, string folder, string file, string before, string device = "update:/")
	{
		XElement root = doc.Root;
		if (root == null)
		{
			return;
		}
		string beforeRel = RelPath(folder, before);
		XElement xElement = root.Element("dataFiles")?.Elements("Item").FirstOrDefault((XElement it) => IsPath(it.Element("filename")?.Value, beforeRel));
		if (xElement == null)
		{
			return;
		}
		RemoveEntries(doc, RelPath(folder, file));
		xElement.AddBeforeSelf(new XElement("Item", new XElement("filename", EnableItem(folder, file, device)), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true"))));
		foreach (XElement item in root.Descendants("filesToEnable").ToList())
		{
			item.Elements("Item").FirstOrDefault((XElement i) => IsPath(i.Value, beforeRel))?.AddBeforeSelf(new XElement("Item", EnableItem(folder, file, device)));
		}
	}

	public static bool DropFolder(IArchiveDirectory root, string folder, IReadOnlyCollection<string>? keep = null)
	{
		int num = 0;
		string prefix = folder.Replace('\\', '/').Trim('/').ToLowerInvariant() + "/";
		IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile != null)
		{
			XDocument xDocument = XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile)));
			foreach (XElement item in xDocument.Root?.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
			{
				if (Under(item.Element("filename")?.Value))
				{
					item.Remove();
					num++;
				}
			}
			foreach (XElement item2 in xDocument.Root?.Descendants("filesToEnable").ToList() ?? new List<XElement>())
			{
				foreach (XElement item3 in item2.Elements("Item").ToList())
				{
					if (Under(item3.Value))
					{
						item3.Remove();
						num++;
					}
				}
			}
			if (num > 0 && archiveFile is IArchiveBinaryFile archiveBinaryFile)
			{
				byte[] array = ZalazyService.SerializeXml(xDocument);
				archiveBinaryFile.Import(new MemoryStream(array));
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.UncompressedSize = (uint)array.Length;
			}
		}
		IArchiveDirectory archiveDirectory = FindDir(root, folder, createMissing: false);
		IArchiveFile[] array2 = archiveDirectory?.GetFiles() ?? Array.Empty<IArchiveFile>();
		foreach (IArchiveFile archiveFile2 in array2)
		{
			if (!Kept(prefix + archiveFile2.Name.ToLowerInvariant()))
			{
				try
				{
					archiveDirectory.DeleteFile(archiveFile2);
					num++;
				}
				catch
				{
				}
			}
		}
		return num > 0;
		bool Kept(string rel)
		{
			return IsKept(rel, prefix, keep);
		}
		bool Under(string? v)
		{
			string text = Update2Places.RelPath(v);
			if (text != null && text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
			{
				return !Kept(text);
			}
			return false;
		}
	}

	private static bool IsKept(string rel, string prefix, IReadOnlyCollection<string>? keep)
	{
		return keep?.Any((string k) => rel.Equals(prefix + k, StringComparison.OrdinalIgnoreCase) || rel.StartsWith(prefix + k + "/", StringComparison.OrdinalIgnoreCase)) ?? false;
	}

	public static bool? FolderPresent(string updateRpfPath, string folder, IReadOnlyCollection<string>? keep = null)
	{
		try
		{
			using UpdatePair updatePair = UpdatePair.OpenRead(updateRpfPath);
			string prefix = folder.Replace('\\', '/').Trim('/').ToLowerInvariant() + "/";
			IArchiveDirectory archiveDirectory = FindDir(updatePair.Root, folder, createMissing: false);
			if (archiveDirectory != null && archiveDirectory.GetFiles().Any((IArchiveFile f) => !IsKept(prefix + f.Name.ToLowerInvariant(), prefix, keep)))
			{
				return true;
			}
			IArchiveFile archiveFile = updatePair.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return false;
			}
			return XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile))).Root?.Element("dataFiles")?.Elements("Item").Any((XElement it) =>
			{
				string text = Update2Places.RelPath(it.Element("filename")?.Value);
				return text != null && text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !IsKept(text, prefix, keep);
			}) == true;
		}
		catch
		{
			return null;
		}
	}

	public static HashSet<string>? AppliedFiles(string updateRpfPath, string folder)
	{
		try
		{
			using UpdatePair updatePair = UpdatePair.OpenRead(updateRpfPath);
			IArchiveFile archiveFile = updatePair.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return null;
			}
			HashSet<string> hashSet = new HashSet<string>(from it in XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile))).Root?.Element("dataFiles")?.Elements("Item") ?? Enumerable.Empty<XElement>()
				select Update2Places.RelPath(it.Element("filename")?.Value) into x
				where x != null
				select (x), StringComparer.OrdinalIgnoreCase);
			HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			IArchiveDirectory archiveDirectory = FindDir(updatePair.Root, folder, createMissing: false);
			if (archiveDirectory == null)
			{
				return hashSet2;
			}
			IArchiveFile[] files = archiveDirectory.GetFiles();
			foreach (IArchiveFile archiveFile2 in files)
			{
				if (hashSet.Contains(RelPath(folder, archiveFile2.Name)))
				{
					hashSet2.Add(archiveFile2.Name);
				}
			}
			return hashSet2;
		}
		catch
		{
			return null;
		}
	}

	public static bool IsApplied(string updateRpfPath, string folder, string file)
	{
		try
		{
			using UpdatePair updatePair = UpdatePair.OpenRead(updateRpfPath);
			IArchiveFile archiveFile = updatePair.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return false;
			}
			XDocument xDocument = XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile)));
			string rel = RelPath(folder, file);
			bool valueOrDefault = xDocument.Root?.Element("dataFiles")?.Elements("Item").Any((XElement it) => IsPath(it.Element("filename")?.Value, rel)) == true;
			bool flag = FindDir(updatePair.Root, folder, createMissing: false)?.GetFiles().Any((IArchiveFile f) => f.Name.Equals(file, StringComparison.OrdinalIgnoreCase)) ?? false;
			return valueOrDefault & flag;
		}
		catch
		{
			return false;
		}
	}

	private static bool IsPath(string? value, string rel)
	{
		return string.Equals(Update2Places.RelPath(value), rel, StringComparison.OrdinalIgnoreCase);
	}

	internal static void ApplyEntries(XDocument doc, string folder, string file, bool install, IEnumerable<string>? ityps, bool last, string device = "update:/")
	{
		string rel = RelPath(folder, file);
		if (!install | last)
		{
			RemoveEntries(doc, rel);
		}
		if (install)
		{
			AddEntries(doc, folder, file, device);
		}
		RemoveInner(doc, rel);
		if (!install)
		{
			return;
		}
		foreach (string item in (ityps ?? Enumerable.Empty<string>()).Where((string y) => !string.IsNullOrWhiteSpace(y)).Distinct(StringComparer.OrdinalIgnoreCase))
		{
			AddItypEntries(doc, folder, file, item, device);
		}
	}

	internal static void AddEntries(XDocument doc, string folder, string file, string device = "update:/")
	{
		XElement xElement = doc.Root ?? throw new InvalidOperationException("content.xml has no root.");
		string rel = RelPath(folder, file);
		XElement xElement2 = xElement.Element("dataFiles");
		if (xElement2 == null)
		{
			xElement2 = new XElement("dataFiles");
			xElement.AddFirst(xElement2);
		}
		Retarget(xElement, rel, EnableItem(folder, file, device));
		if (!xElement2.Elements("Item").Any((XElement it) => IsPath(it.Element("filename")?.Value, rel)))
		{
			xElement2.Add(new XElement("Item", new XElement("filename", EnableItem(folder, file, device)), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true"))));
		}
		XElement xElement3 = ZalazyService.FindTargetFilesToEnable(xElement, createMissing: true);
		if (xElement3 != null && !xElement3.Elements("Item").Any((XElement i) => IsPath(i.Value, rel)))
		{
			xElement3.Add(new XElement("Item", EnableItem(folder, file, device)));
		}
	}

	internal static void AddItypEntries(XDocument doc, string folder, string file, string ytyp, string device = "update:/")
	{
		XElement xElement = doc.Root ?? throw new InvalidOperationException("content.xml has no root.");
		string text = EnableItem(folder, file, device) + "/" + ytyp;
		string rel = (RelPath(folder, file) + "/" + ytyp).ToLowerInvariant();
		XElement xElement2 = xElement.Element("dataFiles");
		if (xElement2 == null)
		{
			xElement2 = new XElement("dataFiles");
			xElement.AddFirst(xElement2);
		}
		Retarget(xElement, rel, text);
		if (!xElement2.Elements("Item").Any((XElement it) => IsPath(it.Element("filename")?.Value, rel)))
		{
			xElement2.Add(new XElement("Item", new XElement("filename", text), new XElement("fileType", "DLC_ITYP_REQUEST"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true"))));
		}
		XElement xElement3 = ZalazyService.FindTargetFilesToEnable(xElement, createMissing: true);
		if (xElement3 != null && !xElement3.Elements("Item").Any((XElement i) => IsPath(i.Value, rel)))
		{
			xElement3.Add(new XElement("Item", text));
		}
	}

	internal static void RemoveInner(XDocument doc, string rel)
	{
		XElement root = doc.Root;
		if (root == null)
		{
			return;
		}
		string prefix = rel.TrimEnd('/') + "/";
		foreach (XElement item in root.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
		{
			if (Inner(item.Element("filename")?.Value))
			{
				item.Remove();
			}
		}
		foreach (XElement item2 in root.Descendants("filesToEnable").ToList())
		{
			foreach (XElement item3 in item2.Elements("Item").ToList())
			{
				if (Inner(item3.Value))
				{
					item3.Remove();
				}
			}
		}
		bool Inner(string? v)
		{
			return (Update2Places.RelPath(v) ?? "").StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
		}
	}

	internal static void RemoveEntries(XDocument doc, string rel)
	{
		XElement root = doc.Root;
		if (root == null)
		{
			return;
		}
		foreach (XElement item in root.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
		{
			if (IsPath(item.Element("filename")?.Value, rel))
			{
				item.Remove();
			}
		}
		foreach (XElement item2 in root.Descendants("filesToEnable").ToList())
		{
			foreach (XElement item3 in item2.Elements("Item").ToList())
			{
				if (IsPath(item3.Value, rel))
				{
					item3.Remove();
				}
			}
		}
	}

	private static IArchiveDirectory? FindDir(IArchiveDirectory root, string folder, bool createMissing)
	{
		IArchiveDirectory archiveDirectory = root.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(folder, StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null || !createMissing)
		{
			return archiveDirectory;
		}
		IArchiveDirectory archiveDirectory2 = root.CreateDirectory();
		archiveDirectory2.Name = folder;
		return archiveDirectory2;
	}
}
