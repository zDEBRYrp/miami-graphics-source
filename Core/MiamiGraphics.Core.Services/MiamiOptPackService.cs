using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.CoreRedux;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Services;

public static class MiamiOptPackService
{
	public sealed record Restore(byte[]? Pack, IReadOnlyDictionary<string, byte[]> Top)
	{
		public static readonly Restore Off = new Restore(null, new Dictionary<string, byte[]>());
	}

	public const string FolderName = "miami_opt";

	public const string ReduxFolderName = "miami_opt_redux";

	public const string MyFolderName = "miami_opt_my";

	public const string MainFile = "miami_opt.rpf";

	public const string MapFile = "miami_opt_map.rpf";

	public const string TexFile = "miami_opt_tex.rpf";

	private const string TargetChangeSet = "CCS_TITLE_UPDATE_STREAMING";

	private const string RootName = "CDataFileMgr__ContentsOfDataFileXml";

	private static string EnableItem(string folder, string file)
	{
		return "update:/" + folder + "/" + file;
	}

	private static string Suffix(string file)
	{
		return "/miami_opt/" + file;
	}

	public static void Set(string updateRpfPath, byte[]? mainBytes, byte[]? texBytes, Action<XDocument>? contentEdit = null, Restore? restore = null)
	{
		Apply("set", updateRpfPath, touchMiami: true, mainBytes, texBytes, (mainBytes != null || texBytes != null) ? Array.Empty<KeyValuePair<string, byte[]>>() : null, contentEdit, restore);
	}

	public static void SetRedux(string updateRpfPath, IReadOnlyList<KeyValuePair<string, byte[]>> packs, Action<XDocument>? contentEdit = null, Restore? restore = null)
	{
		Apply("redux", updateRpfPath, packs.Count > 0, null, null, packs, contentEdit, restore);
	}

	public static void SetMy(string updateRpfPath, IReadOnlyList<KeyValuePair<string, byte[]>> packs, Action<XDocument>? contentEdit = null, Restore? restore = null)
	{
		Apply("my", updateRpfPath, packs.Count > 0, null, null, (packs.Count > 0) ? Array.Empty<KeyValuePair<string, byte[]>>() : null, contentEdit, restore, packs);
	}

	public static void EditContent(string updateRpfPath, Action<XDocument> contentEdit)
	{
		Apply("edit", updateRpfPath, touchMiami: false, null, null, null, contentEdit);
	}

	private static void Apply(string kind, string updateRpfPath, bool touchMiami, byte[]? mainBytes, byte[]? texBytes, IReadOnlyList<KeyValuePair<string, byte[]>>? redux, Action<XDocument>? contentEdit, Restore? restore = null, IReadOnlyList<KeyValuePair<string, byte[]>>? my = null)
	{
		OptCoreShadow.Ticket ticket = OptCoreShadow.Begin(kind);
		try
		{
			ApplyInner(ticket, updateRpfPath, touchMiami, mainBytes, texBytes, redux, contentEdit, restore, my);
		}
		catch (Exception ex)
		{
			OptCoreShadow.After(ticket, ex.GetType().Name + ": " + ex.Message);
			throw;
		}
		OptCoreShadow.After(ticket, null);
	}

	private static void ApplyInner(OptCoreShadow.Ticket? shadow, string updateRpfPath, bool touchMiami, byte[]? mainBytes, byte[]? texBytes, IReadOnlyList<KeyValuePair<string, byte[]>>? redux, Action<XDocument>? contentEdit, Restore? restore, IReadOnlyList<KeyValuePair<string, byte[]>>? my)
	{
		byte[] array = null;
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		if (redux != null)
		{
			foreach (IGrouping<string, KeyValuePair<string, byte[]>> item2 in redux.GroupBy((KeyValuePair<string, byte[]> p) => p.Key, StringComparer.OrdinalIgnoreCase))
			{
				if (item2.Count() > 1)
				{
					throw new InvalidOperationException(Loc.T("error.optPack.duplicatePack", ("folder", "miami_opt_redux"), ("name", item2.Key)));
				}
			}
		}
		if (my != null)
		{
			foreach (IGrouping<string, KeyValuePair<string, byte[]>> item3 in my.GroupBy((KeyValuePair<string, byte[]> p) => p.Key, StringComparer.OrdinalIgnoreCase))
			{
				if (item3.Count() > 1)
				{
					throw new InvalidOperationException(Loc.T("error.optPack.duplicatePack", ("folder", "miami_opt_my"), ("name", item3.Key)));
				}
			}
		}
		if (my == null)
		{
			my = (((touchMiami && (mainBytes != null || texBytes != null)) || (redux?.Count ?? 0) > 0) ? Array.Empty<KeyValuePair<string, byte[]>>() : null);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) ?? throw UpdateRpfContentXml.Missing(rageArchiveWrapper.Root);
		byte[] array2 = ReadEntryDecoded(archiveFile);
		XDocument doc = XDocument.Parse(DecodeText(array2));
		if (touchMiami)
		{
			(string, byte[])[] array3 = new (string, byte[])[3]
			{
				("miami_opt.rpf", mainBytes),
				("miami_opt_map.rpf", array),
				("miami_opt_tex.rpf", texBytes)
			};
			for (int num = 0; num < array3.Length; num++)
			{
				(string, byte[]) tuple = array3[num];
				var (file, _) = tuple;
				if (tuple.Item2 != null)
				{
					AddEntries(doc, "miami_opt", file);
				}
				else
				{
					RemoveEntriesBySuffix(doc, Suffix(file));
				}
			}
		}
		if (redux != null)
		{
			RemoveEntriesInFolder(doc, "miami_opt_redux");
			foreach (KeyValuePair<string, byte[]> item4 in redux)
			{
				AddEntries(doc, "miami_opt_redux", item4.Key);
			}
		}
		if (my != null)
		{
			RemoveEntriesInFolder(doc, "miami_opt_my");
			foreach (KeyValuePair<string, byte[]> item5 in my)
			{
				AddEntries(doc, "miami_opt_my", item5.Key);
			}
		}
		OptCoreShadow.RunEdit(shadow, contentEdit, doc);
		if (restore != null)
		{
			if (restore.Pack != null)
			{
				AddEntriesLast(doc, "miami_opt", "redux_restore.rpf");
			}
			else
			{
				RemoveEntriesBySuffix(doc, Suffix("redux_restore.rpf"));
			}
		}
		OptCoreShadow.Plan(shadow, rageArchiveWrapper.Root, archiveFile.Name, array2, touchMiami, mainBytes, texBytes, redux, my, restore);
		if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
		{
			byte[] array4 = SerializeXml(doc);
			OptCoreShadow.Note(shadow, archiveFile.Name, array4);
			archiveBinaryFile.Import(new MemoryStream(array4));
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.UncompressedSize = (uint)array4.Length;
		}
		bool createMissing = mainBytes != null || array != null || texBytes != null;
		IArchiveDirectory archiveDirectory = (touchMiami ? FindDir(rageArchiveWrapper.Root, "miami_opt", createMissing) : null);
		if (archiveDirectory != null)
		{
			(string, byte[])[] array3 = new (string, byte[])[3]
			{
				("miami_opt.rpf", mainBytes),
				("miami_opt_map.rpf", array),
				("miami_opt_tex.rpf", texBytes)
			};
			for (int num = 0; num < array3.Length; num++)
			{
				(string, byte[]) tuple3 = array3[num];
				string file2 = tuple3.Item1;
				byte[] item = tuple3.Item2;
				IArchiveFile archiveFile2 = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(file2, StringComparison.OrdinalIgnoreCase));
				if (item != null)
				{
					IArchiveBinaryFile obj = (archiveFile2 as IArchiveBinaryFile) ?? archiveDirectory.CreateBinaryFile();
					obj.Name = file2;
					obj.Import(new MemoryStream(item));
					obj.IsCompressed = false;
					obj.IsEncrypted = false;
					obj.UncompressedSize = (uint)item.Length;
					OptCoreShadow.Note(shadow, archiveDirectory.Name + "/" + file2, item);
				}
				else if (archiveFile2 != null)
				{
					try
					{
						archiveDirectory.DeleteFile(archiveFile2);
						OptCoreShadow.Note(shadow, archiveDirectory.Name + "/" + archiveFile2.Name, null);
					}
					catch
					{
					}
				}
			}
		}
		if (redux != null)
		{
			WriteFolder(rageArchiveWrapper.Root, "miami_opt_redux", redux, shadow);
		}
		if (my != null)
		{
			WriteFolder(rageArchiveWrapper.Root, "miami_opt_my", my, shadow);
		}
		if (restore != null)
		{
			IArchiveDirectory archiveDirectory2 = FindDir(rageArchiveWrapper.Root, "miami_opt", restore.Pack != null);
			IArchiveFile archiveFile3 = archiveDirectory2?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("redux_restore.rpf", StringComparison.OrdinalIgnoreCase));
			if (restore.Pack != null)
			{
				IArchiveBinaryFile obj3 = (archiveFile3 as IArchiveBinaryFile) ?? archiveDirectory2.CreateBinaryFile();
				obj3.Name = "redux_restore.rpf";
				obj3.Import(new MemoryStream(restore.Pack));
				obj3.IsCompressed = false;
				obj3.IsEncrypted = false;
				obj3.UncompressedSize = (uint)restore.Pack.Length;
				OptCoreShadow.Note(shadow, archiveDirectory2.Name + "/redux_restore.rpf", restore.Pack);
			}
			else if (archiveFile3 != null)
			{
				try
				{
					archiveDirectory2.DeleteFile(archiveFile3);
					OptCoreShadow.Note(shadow, archiveDirectory2.Name + "/" + archiveFile3.Name, null);
				}
				catch
				{
				}
			}
			foreach (var (path, bytes) in restore.Top)
			{
				WriteFile(rageArchiveWrapper.Root, path, bytes, shadow);
			}
		}
		rageArchiveWrapper.Flush();
	}

	private static void WriteFolder(IArchiveDirectory root, string folder, IReadOnlyList<KeyValuePair<string, byte[]>> packs, OptCoreShadow.Ticket? shadow = null)
	{
		IArchiveDirectory archiveDirectory = FindDir(root, folder, packs.Count > 0);
		if (archiveDirectory == null)
		{
			return;
		}
		HashSet<string> keep = new HashSet<string>(packs.Select((KeyValuePair<string, byte[]> p) => p.Key), StringComparer.OrdinalIgnoreCase);
		foreach (IArchiveFile item in (from f in archiveDirectory.GetFiles()
			where !keep.Contains(f.Name)
			select f).ToList())
		{
			try
			{
				archiveDirectory.DeleteFile(item);
				OptCoreShadow.Note(shadow, archiveDirectory.Name + "/" + item.Name, null);
			}
			catch
			{
			}
		}
		foreach (KeyValuePair<string, byte[]> pack in packs)
		{
			var (file, array2) = pack;
			IArchiveBinaryFile obj2 = (archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(file, StringComparison.OrdinalIgnoreCase)) as IArchiveBinaryFile) ?? archiveDirectory.CreateBinaryFile();
			obj2.Name = file;
			obj2.Import(new MemoryStream(array2));
			obj2.IsCompressed = false;
			obj2.IsEncrypted = false;
			obj2.UncompressedSize = (uint)array2.Length;
			OptCoreShadow.Note(shadow, archiveDirectory.Name + "/" + file, array2);
		}
	}

	internal static void WriteFile(IArchiveDirectory root, string path, byte[] bytes, OptCoreShadow.Ticket? shadow = null)
	{
		string[] parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length == 0)
		{
			return;
		}
		IArchiveDirectory archiveDirectory = root;
		List<string> list = new List<string>();
		string[] subArray = parts[..^1];
		foreach (string part in subArray)
		{
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 == null)
			{
				archiveDirectory2 = archiveDirectory.CreateDirectory();
				archiveDirectory2.Name = part;
			}
			archiveDirectory = archiveDirectory2;
			list.Add(archiveDirectory2.Name);
		}
		string text = string.Concat(list.Select((string r) => r + "/"));
		IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
		bool flag = ReduxOptRestore.IsRsc7(bytes);
		if (archiveFile != null && archiveFile is IArchiveResourceFile != flag)
		{
			archiveDirectory.DeleteFile(archiveFile);
			OptCoreShadow.Note(shadow, text + archiveFile.Name, null);
			archiveFile = null;
		}
		if (flag)
		{
			IArchiveResourceFile obj = (archiveFile as IArchiveResourceFile) ?? archiveDirectory.CreateResourceFile();
			obj.Name = parts[^1];
			obj.Import(new MemoryStream(bytes, writable: false));
			OptCoreShadow.Note(shadow, text + parts[^1], bytes);
		}
		else
		{
			IArchiveBinaryFile obj2 = (archiveFile as IArchiveBinaryFile) ?? archiveDirectory.CreateBinaryFile();
			obj2.Name = parts[^1];
			obj2.Import(new MemoryStream(bytes, writable: false));
			obj2.IsCompressed = false;
			obj2.IsEncrypted = false;
			obj2.UncompressedSize = (uint)bytes.Length;
			OptCoreShadow.Note(shadow, text + parts[^1], bytes);
		}
	}

	public static List<string> ReduxApplied(string updateRpfPath)
	{
		return FolderApplied(updateRpfPath, "miami_opt_redux");
	}

	public static List<string> MyApplied(string updateRpfPath)
	{
		return FolderApplied(updateRpfPath, "miami_opt_my");
	}

	private static List<string> FolderApplied(string updateRpfPath, string folder)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return new List<string>();
			}
			XDocument xDocument = XDocument.Parse(DecodeText(ReadEntryDecoded(archiveFile)));
			return Enumerable.Where(predicate: (FindDir(rageArchiveWrapper.Root, folder, createMissing: false)?.GetFiles().Select((IArchiveFile f) => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>()).Contains, source: xDocument.Root?.Element("dataFiles")?.Elements("Item").Select((XElement it) => (it.Element("filename")?.Value ?? "").Trim()).Where((string v) => v.Contains("/" + folder + "/", StringComparison.OrdinalIgnoreCase))
				.Select((string v) => v.Substring(v.LastIndexOf('/') + 1))).ToList() ?? new List<string>();
		}
		catch
		{
			return new List<string>();
		}
	}

	public static bool IsApplied(string updateRpfPath, string file)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return false;
			}
			bool valueOrDefault = XDocument.Parse(DecodeText(ReadEntryDecoded(archiveFile))).Root?.Element("dataFiles")?.Elements("Item").Any((XElement it) => (it.Element("filename")?.Value ?? "").Trim().EndsWith(Suffix(file), StringComparison.OrdinalIgnoreCase)) == true;
			bool flag = FindDir(rageArchiveWrapper.Root, "miami_opt", createMissing: false)?.GetFiles().Any((IArchiveFile f) => f.Name.Equals(file, StringComparison.OrdinalIgnoreCase)) ?? false;
			return valueOrDefault & flag;
		}
		catch
		{
			return false;
		}
	}

	internal static void AddEntries(XDocument doc, string folder, string file)
	{
		XElement xElement = doc.Root ?? throw new InvalidOperationException("content.xml has no root.");
		string suffix = "/" + folder + "/" + file;
		XElement xElement2 = xElement.Element("dataFiles");
		if (xElement2 == null)
		{
			xElement2 = new XElement("dataFiles");
			xElement.AddFirst(xElement2);
		}
		if (!xElement2.Elements("Item").Any((XElement it) => (it.Element("filename")?.Value ?? "").Trim().EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
		{
			xElement2.Add(new XElement("Item", new XElement("filename", EnableItem(folder, file)), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true"))));
		}
		XElement xElement3 = FindTargetFilesToEnable(xElement);
		foreach (XElement item in (from i in xElement3.Elements("Item")
			where i.Value.Trim().EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
			select i).ToList())
		{
			item.Remove();
		}
		XElement content = new XElement("Item", EnableItem(folder, file));
		XElement xElement4 = xElement3.Elements("Item").FirstOrDefault((XElement i) => !IsVanillaTitleUpdateItem(i.Value) && !i.Value.Contains("/miami_opt/", StringComparison.OrdinalIgnoreCase) && !i.Value.Contains("/miami_opt_redux/", StringComparison.OrdinalIgnoreCase) && !i.Value.Contains("/miami_opt_my/", StringComparison.OrdinalIgnoreCase) && !i.Value.Contains("/miami_opt_layers/", StringComparison.OrdinalIgnoreCase));
		if (xElement4 != null)
		{
			xElement4.AddBeforeSelf(content);
		}
		else
		{
			xElement3.Add(content);
		}
	}

	private static void AddEntriesLast(XDocument doc, string folder, string file)
	{
		XElement xElement = doc.Root ?? throw new InvalidOperationException("content.xml has no root.");
		RemoveEntriesBySuffix(doc, "/" + folder + "/" + file);
		XElement xElement2 = xElement.Element("dataFiles");
		if (xElement2 == null)
		{
			xElement2 = new XElement("dataFiles");
			xElement.AddFirst(xElement2);
		}
		xElement2.Add(new XElement("Item", new XElement("filename", EnableItem(folder, file)), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true"))));
		FindTargetFilesToEnable(xElement).Add(new XElement("Item", EnableItem(folder, file)));
	}

	private static void RemoveEntriesInFolder(XDocument doc, string folder)
	{
		XElement root = doc.Root;
		if (root == null)
		{
			return;
		}
		string value = "/" + folder + "/";
		foreach (XElement item in root.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
		{
			if ((item.Element("filename")?.Value ?? "").Contains(value, StringComparison.OrdinalIgnoreCase))
			{
				item.Remove();
			}
		}
		foreach (XElement item2 in root.Descendants("filesToEnable").ToList())
		{
			foreach (XElement item3 in item2.Elements("Item").ToList())
			{
				if (item3.Value.Contains(value, StringComparison.OrdinalIgnoreCase))
				{
					item3.Remove();
				}
			}
		}
	}

	internal static bool IsVanillaTitleUpdateItem(string value)
	{
		string text = value.Trim().Replace('\\', '/');
		if (!text.StartsWith("update:/%PLATFORM%/", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("update:/x64/", StringComparison.OrdinalIgnoreCase))
		{
			return text.StartsWith("update:/common/", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	internal static void RemoveEntriesBySuffix(XDocument doc, string suffix)
	{
		XElement root = doc.Root;
		if (root == null)
		{
			return;
		}
		foreach (XElement item in root.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
		{
			if ((item.Element("filename")?.Value ?? "").Trim().EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
			{
				item.Remove();
			}
		}
		foreach (XElement item2 in root.Descendants("filesToEnable").ToList())
		{
			foreach (XElement item3 in item2.Elements("Item").ToList())
			{
				if (item3.Value.Trim().EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
				{
					item3.Remove();
				}
			}
		}
	}

	private static XElement FindTargetFilesToEnable(XElement root)
	{
		XElement xElement = root.Element("contentChangeSets");
		if (xElement == null)
		{
			xElement = new XElement("contentChangeSets");
			root.Add(xElement);
		}
		List<XElement> list = xElement.Elements("Item").ToList();
		XElement xElement2 = list.FirstOrDefault((XElement i) => string.Equals(i.Element("changeSetName")?.Value?.Trim(), "CCS_TITLE_UPDATE_STREAMING", StringComparison.OrdinalIgnoreCase));
		if (xElement2 != null)
		{
			return EnsureFilesToEnable(xElement2);
		}
		XElement xElement3 = null;
		int num = -1;
		foreach (XElement item in list)
		{
			if (item.Element("executionConditions") == null)
			{
				int num2 = item.Element("filesToEnable")?.Elements("Item").Count() ?? 0;
				if (num2 > num)
				{
					num = num2;
					xElement3 = item;
				}
			}
		}
		if (xElement3 != null)
		{
			return EnsureFilesToEnable(xElement3);
		}
		XElement xElement4 = new XElement("Item", new XElement("changeSetName", "CCS_TITLE_UPDATE_STREAMING"), new XElement("filesToEnable"));
		xElement.Add(xElement4);
		return xElement4.Element("filesToEnable");
	}

	private static XElement EnsureFilesToEnable(XElement changeSetItem)
	{
		XElement xElement = changeSetItem.Element("filesToEnable");
		if (xElement == null)
		{
			xElement = new XElement("filesToEnable");
			changeSetItem.Add(xElement);
		}
		return xElement;
	}

	internal static IArchiveDirectory? FindDir(IArchiveDirectory root, string folder, bool createMissing)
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

	internal static XDocument ReadContentXml(IArchiveFile entry)
	{
		return XDocument.Parse(DecodeText(ReadEntryDecoded(entry)));
	}

	internal static byte[] ReadEntryDecoded(IArchiveFile file)
	{
		if (file is IArchiveBinaryFile archiveBinaryFile)
		{
			using MemoryStream memoryStream = new MemoryStream();
			archiveBinaryFile.Export(memoryStream);
			byte[] array = memoryStream.ToArray();
			if (archiveBinaryFile.IsEncrypted)
			{
				uint num = (uint)((int)GTA5Hash.CalculateHash(archiveBinaryFile.Name) + (int)archiveBinaryFile.UncompressedSize + 61) % 101u;
				byte[][] pC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
				byte[] array2 = ((pC_NG_KEYS != null) ? pC_NG_KEYS[num] : null);
				if (array2 != null && array2.Length != 0)
				{
					array = GTA5Crypto.Decrypt(array, array2);
				}
			}
			if (archiveBinaryFile.IsCompressed)
			{
				using (DeflateStream deflateStream = new DeflateStream(new MemoryStream(array), CompressionMode.Decompress))
				{
					using MemoryStream memoryStream2 = new MemoryStream();
					deflateStream.CopyTo(memoryStream2);
					return memoryStream2.ToArray();
				}
			}
			return array;
		}
		using MemoryStream memoryStream3 = new MemoryStream();
		file.Export(memoryStream3);
		return memoryStream3.ToArray();
	}

	internal static string DecodeText(byte[] bytes)
	{
		string text = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true).ReadToEnd();
		if (!text.TrimStart('\ufeff', ' ', '\t', '\r', '\n').StartsWith("<"))
		{
			text = Encoding.Unicode.GetString(bytes);
		}
		int num = text.IndexOf('<');
		if (num > 0)
		{
			text = text.Substring(num);
		}
		int num2 = text.IndexOf("</CDataFileMgr__ContentsOfDataFileXml>", StringComparison.OrdinalIgnoreCase);
		if (num2 >= 0)
		{
			text = text.Substring(0, num2 + "</CDataFileMgr__ContentsOfDataFileXml>".Length);
		}
		else
		{
			int num3 = text.LastIndexOf('>');
			if (num3 >= 0)
			{
				text = text.Substring(0, num3 + 1);
			}
		}
		return text;
	}

	internal static byte[] SerializeXml(XDocument doc)
	{
		StringBuilder stringBuilder = new StringBuilder();
		using (XmlWriter writer = XmlWriter.Create(stringBuilder, new XmlWriterSettings
		{
			Indent = true,
			IndentChars = "    ",
			NewLineChars = "\n",
			Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
			OmitXmlDeclaration = false
		}))
		{
			doc.Save(writer);
		}
		return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(stringBuilder.ToString());
	}
}
