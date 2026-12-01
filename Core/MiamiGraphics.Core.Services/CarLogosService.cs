using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Services;

public static class CarLogosService
{
	public sealed record Overlay(string Folder, string File)
	{
		public string EnableItem => "update:/" + Folder + "/" + File;

		public string Suffix => "/" + Folder + "/" + File;
	}

	public sealed record DetectResult(bool Found, IReadOnlyList<string> Paths, IReadOnlyList<string> Hits);

	public const string FileName = "miami_cars.rpf";

	public const string FolderName = "car_logos";

	public const string EnableItem = "update:/car_logos/miami_cars.rpf";

	public const string TargetChangeSet = "CCS_TITLE_UPDATE_STREAMING";

	private const string RootName = "CDataFileMgr__ContentsOfDataFileXml";

	private const string PathSuffix = "/car_logos/miami_cars.rpf";

	public static readonly Overlay Logos = new Overlay("car_logos", "miami_cars.rpf");

	public static readonly IReadOnlyList<string> DefaultSignature = new string[13]
	{
		"majestic_veh_brand_alfaromeo.ytd", "majestic_veh_brand_audi.ytd", "majestic_veh_brand_bmw.ytd", "majestic_veh_brand_bugatti.ytd", "majestic_veh_brand_chevrolet.ytd", "majestic_veh_brand_dodge.ytd", "majestic_veh_brand_ferrari.ytd", "majestic_veh_brand_ford.ytd", "majestic_veh_brand_lamborghini.ytd", "majestic_veh_brand_lexus.ytd",
		"majestic_veh_brand_mercedes.ytd", "majestic_veh_brand_porsche.ytd", "majestic_vehshare.ytd"
	};

	private const long MaxInspectBytes = 134217728L;

	private const int MaxWalkDepth = 6;

	public static bool Apply(string updateRpfPath, byte[] packBytes)
	{
		if (packBytes == null || packBytes.Length == 0)
		{
			throw new ArgumentException("miami_cars.rpf bytes empty", "packBytes");
		}
		return Mutate(updateRpfPath, enable: true, packBytes, Logos);
	}

	public static bool Remove(string updateRpfPath)
	{
		return Mutate(updateRpfPath, enable: false, null, Logos);
	}

	public static bool IsApplied(string updateRpfPath)
	{
		return IsOverlayApplied(updateRpfPath, Logos);
	}

	public static bool ApplyOverlay(string updateRpfPath, byte[] packBytes, Overlay o)
	{
		if (packBytes == null || packBytes.Length == 0)
		{
			throw new ArgumentException(o.File + " bytes empty", "packBytes");
		}
		return Mutate(updateRpfPath, enable: true, packBytes, o);
	}

	public static bool RemoveOverlay(string updateRpfPath, Overlay o)
	{
		return Mutate(updateRpfPath, enable: false, null, o);
	}

	public static bool IsOverlayApplied(string updateRpfPath, Overlay o)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return false;
			}
			bool flag = DataFilesHasEntry(XDocument.Parse(DecodeText(ReadEntryDecoded(archiveFile))), o);
			bool flag2 = FindPackDir(rageArchiveWrapper.Root, createMissing: false, o)?.GetFiles().Any((IArchiveFile f) => f.Name.Equals(o.File, StringComparison.OrdinalIgnoreCase)) ?? false;
			return flag & flag2;
		}
		catch
		{
			return false;
		}
	}

	public static IReadOnlyList<string> SignatureFromPack(byte[] packBytes)
	{
		List<string> list = new List<string>();
		try
		{
			using MemoryStream stream = new MemoryStream(packBytes);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, "miami_cars.rpf", leaveOpen: true);
			IArchiveFile[] files = rageArchiveWrapper.Root.GetFiles();
			for (int i = 0; i < files.Length; i++)
			{
				string text = files[i].Name ?? "";
				if (text.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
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

	public static DetectResult DetectExisting(string updateRpfPath, IReadOnlyCollection<string>? signature = null)
	{
		IReadOnlyCollection<string>? collection;
		if (signature == null || signature.Count <= 0)
		{
			IReadOnlyCollection<string> defaultSignature = DefaultSignature;
			collection = defaultSignature;
		}
		else
		{
			collection = signature;
		}
		HashSet<string> sig = new HashSet<string>(collection, StringComparer.OrdinalIgnoreCase);
		List<string> paths = new List<string>();
		List<string> hits = new List<string>();
		try
		{
			if (!File.Exists(updateRpfPath))
			{
				return new DetectResult(Found: false, paths, hits);
			}
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			WalkRpfEntries(rageArchiveWrapper.Root, "update:/", 0, (string path, IArchiveBinaryFile bin) =>
			{
				if (IsOwnPath(path) || bin.Size > 134217728)
				{
					return;
				}
				foreach (string item in CollectLeafNames(bin))
				{
					if (sig.Contains(item))
					{
						paths.Add(path);
						if (!hits.Contains(item, StringComparer.OrdinalIgnoreCase))
						{
							hits.Add(item);
						}
						break;
					}
				}
			});
		}
		catch
		{
		}
		return new DetectResult(paths.Count > 0, paths, hits);
	}

	private static bool IsOwnPath(string path)
	{
		string text = path.Replace('\\', '/');
		if (!text.EndsWith("/car_logos/miami_cars.rpf", StringComparison.OrdinalIgnoreCase))
		{
			return text.EndsWith(VehicleDirtService.MajesticOverlay.Suffix, StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static void WalkRpfEntries(IArchiveDirectory dir, string prefix, int depth, Action<string, IArchiveBinaryFile> action)
	{
		if (depth > 6)
		{
			return;
		}
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (archiveFile.Name != null && archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) && archiveFile is IArchiveBinaryFile arg)
			{
				try
				{
					action(prefix + archiveFile.Name, arg);
				}
				catch
				{
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			WalkRpfEntries(archiveDirectory, prefix + archiveDirectory.Name + "/", depth + 1, action);
		}
	}

	private static List<string> CollectLeafNames(IArchiveBinaryFile rpfEntry)
	{
		List<string> list = new List<string>();
		try
		{
			using MemoryStream memoryStream = new MemoryStream();
			rpfEntry.Export(memoryStream);
			memoryStream.Position = 0L;
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(memoryStream, rpfEntry.Name, leaveOpen: true);
			WalkNames(rageArchiveWrapper.Root, list, 0);
		}
		catch
		{
		}
		return list;
	}

	private static void WalkNames(IArchiveDirectory dir, List<string> acc, int depth)
	{
		if (depth <= 3 && acc.Count <= 8000)
		{
			IArchiveFile[] files = dir.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				acc.Add(archiveFile.Name);
			}
			IArchiveDirectory[] directories = dir.GetDirectories();
			for (int i = 0; i < directories.Length; i++)
			{
				WalkNames(directories[i], acc, depth + 1);
			}
		}
	}

	private static bool Mutate(string updateRpfPath, bool enable, byte[]? packBytes, Overlay o)
	{
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		MutateOn(rageArchiveWrapper.Root, enable, packBytes, o);
		rageArchiveWrapper.Flush();
		return true;
	}

	public static bool MutateOn(IArchiveDirectory root, bool enable, byte[]? packBytes, Overlay o)
	{
		if (enable && (packBytes == null || packBytes.Length == 0))
		{
			throw new ArgumentException(o.File + " bytes empty", "packBytes");
		}
		IArchiveFile? archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) ?? throw UpdateRpfContentXml.Missing(root);
		XDocument doc = XDocument.Parse(DecodeText(ReadEntryDecoded(archiveFile)));
		if (enable)
		{
			AddEntries(doc, o);
		}
		else
		{
			RemoveEntriesBySuffix(doc, o.Suffix);
		}
		if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
		{
			byte[] array = SerializeXml(doc);
			archiveBinaryFile.Import(new MemoryStream(array));
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.UncompressedSize = (uint)array.Length;
		}
		IArchiveDirectory archiveDirectory = FindPackDir(root, enable, o);
		if (archiveDirectory == null)
		{
			if (enable)
			{
				throw new InvalidOperationException(o.Folder + " directory could not be created in update.rpf.");
			}
		}
		else
		{
			IArchiveFile archiveFile2 = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(o.File, StringComparison.OrdinalIgnoreCase));
			if (enable)
			{
				if (archiveFile2 is IArchiveBinaryFile archiveBinaryFile2)
				{
					archiveBinaryFile2.Import(new MemoryStream(packBytes));
					archiveBinaryFile2.IsCompressed = false;
					archiveBinaryFile2.IsEncrypted = false;
					archiveBinaryFile2.UncompressedSize = (uint)packBytes.Length;
				}
				else
				{
					IArchiveBinaryFile archiveBinaryFile3 = archiveDirectory.CreateBinaryFile();
					archiveBinaryFile3.Name = o.File;
					archiveBinaryFile3.Import(new MemoryStream(packBytes));
					archiveBinaryFile3.IsCompressed = false;
					archiveBinaryFile3.IsEncrypted = false;
					archiveBinaryFile3.UncompressedSize = (uint)packBytes.Length;
				}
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
		return true;
	}

	private static bool DataFilesHasEntry(XDocument doc, Overlay o)
	{
		return (doc.Root?.Element("dataFiles"))?.Elements("Item").Any((XElement it) => (it.Element("filename")?.Value ?? "").Trim().EndsWith(o.Suffix, StringComparison.OrdinalIgnoreCase)) ?? false;
	}

	private static bool AddEntries(XDocument doc, Overlay o)
	{
		XElement xElement = doc.Root ?? throw new InvalidOperationException("content.xml has no root.");
		bool result = false;
		XElement xElement2 = xElement.Element("dataFiles");
		if (xElement2 == null)
		{
			xElement2 = new XElement("dataFiles");
			xElement.AddFirst(xElement2);
			result = true;
		}
		if (!DataFilesHasEntry(doc, o))
		{
			xElement2.Add(new XElement("Item", new XElement("filename", o.EnableItem), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true"))));
			result = true;
		}
		XElement xElement3 = FindTargetFilesToEnable(xElement, createMissing: true);
		if (xElement3 != null && !xElement3.Elements("Item").Any((XElement i) => i.Value.Trim().EndsWith(o.Suffix, StringComparison.OrdinalIgnoreCase)))
		{
			xElement3.Add(new XElement("Item", o.EnableItem));
			result = true;
		}
		return result;
	}

	private static bool RemoveEntriesBySuffix(XDocument doc, string suffix)
	{
		XElement root = doc.Root;
		if (root == null)
		{
			return false;
		}
		bool result = false;
		foreach (XElement item in root.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
		{
			if ((item.Element("filename")?.Value ?? "").Trim().EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
			{
				item.Remove();
				result = true;
			}
		}
		foreach (XElement item2 in root.Descendants("filesToEnable").ToList())
		{
			foreach (XElement item3 in item2.Elements("Item").ToList())
			{
				if (item3.Value.Trim().EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
				{
					item3.Remove();
					result = true;
				}
			}
		}
		return result;
	}

	private static XElement? FindTargetFilesToEnable(XElement root, bool createMissing)
	{
		XElement xElement = root.Element("contentChangeSets");
		if (xElement == null)
		{
			if (!createMissing)
			{
				return null;
			}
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
		if (!createMissing)
		{
			return null;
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

	private static IArchiveDirectory? FindPackDir(IArchiveDirectory root, bool createMissing, Overlay o)
	{
		IArchiveDirectory archiveDirectory = root.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(o.Folder, StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			return archiveDirectory;
		}
		if (!createMissing)
		{
			return null;
		}
		IArchiveDirectory archiveDirectory2 = root.CreateDirectory();
		archiveDirectory2.Name = o.Folder;
		return archiveDirectory2;
	}

	private static byte[] ReadEntryDecoded(IArchiveFile file)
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

	private static string DecodeText(byte[] bytes)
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

	private static byte[] SerializeXml(XDocument doc)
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
