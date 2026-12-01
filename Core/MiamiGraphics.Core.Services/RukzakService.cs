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

public static class RukzakService
{
	public enum RukzakSource
	{
		None,
		Ours,
		OursOutdated
	}

	public sealed class RukzakStatus
	{
		public RukzakSource Source { get; init; }

		public int NulledModels { get; init; }
	}

	public const string FileName = "miami_rukzak_v2.rpf";

	public const string FolderName = "rukzak";

	public const string EnableItem = "update:/rukzak/miami_rukzak_v2.rpf";

	public const string TargetChangeSet = "CCS_TITLE_UPDATE_STREAMING";

	private const string RootName = "CDataFileMgr__ContentsOfDataFileXml";

	private const string PathSuffix = "/rukzak/miami_rukzak_v2.rpf";

	private const string LegacyFileName = "miami_rukzak.rpf";

	private const string LegacyPathSuffix = "/rukzak/miami_rukzak.rpf";

	private const long MaxScanBytes = 33554432L;

	public static bool Apply(string updateRpfPath, byte[] rpfBytes)
	{
		if (rpfBytes == null || rpfBytes.Length == 0)
		{
			throw new ArgumentException("miami_rukzak.rpf bytes empty", "rpfBytes");
		}
		return Mutate(updateRpfPath, enable: true, rpfBytes);
	}

	public static bool Remove(string updateRpfPath)
	{
		return Mutate(updateRpfPath, enable: false, null);
	}

	public static bool IsApplied(string updateRpfPath)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return false;
			}
			XDocument doc = XDocument.Parse(DecodeText(ReadEntryDecoded(archiveFile)));
			IArchiveDirectory dir = FindDir(rageArchiveWrapper.Root, createMissing: false);
			return Has("/rukzak/miami_rukzak_v2.rpf", "miami_rukzak_v2.rpf") || Has("/rukzak/miami_rukzak.rpf", "miami_rukzak.rpf");
			bool Has(string suffix, string name)
			{
				if (DataFilesHas(doc, suffix))
				{
					return dir?.GetFiles().Any((IArchiveFile f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? false;
				}
				return false;
			}
		}
		catch
		{
			return false;
		}
	}

	private static bool Mutate(string updateRpfPath, bool enable, byte[]? rpfBytes)
	{
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		MutateOn(rageArchiveWrapper.Root, enable, rpfBytes);
		rageArchiveWrapper.Flush();
		return true;
	}

	public static bool MutateOn(IArchiveDirectory root, bool enable, byte[]? rpfBytes)
	{
		if (enable && (rpfBytes == null || rpfBytes.Length == 0))
		{
			throw new ArgumentException("miami_rukzak.rpf bytes empty", "rpfBytes");
		}
		IArchiveFile? archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) ?? throw UpdateRpfContentXml.Missing(root);
		XDocument doc = XDocument.Parse(DecodeText(ReadEntryDecoded(archiveFile)));
		RemoveEntries(doc, "/rukzak/miami_rukzak.rpf");
		if (enable)
		{
			AddEntries(doc);
		}
		else
		{
			RemoveEntries(doc, "/rukzak/miami_rukzak_v2.rpf");
		}
		if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
		{
			byte[] array = SerializeXml(doc);
			archiveBinaryFile.Import(new MemoryStream(array));
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.UncompressedSize = (uint)array.Length;
		}
		IArchiveDirectory archiveDirectory = FindDir(root, enable);
		if (archiveDirectory == null)
		{
			if (enable)
			{
				throw new InvalidOperationException("rukzak directory could not be created in update.rpf.");
			}
		}
		else
		{
			IArchiveFile archiveFile2 = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("miami_rukzak.rpf", StringComparison.OrdinalIgnoreCase));
			if (archiveFile2 != null)
			{
				try
				{
					archiveDirectory.DeleteFile(archiveFile2);
				}
				catch
				{
				}
			}
			IArchiveFile archiveFile3 = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("miami_rukzak_v2.rpf", StringComparison.OrdinalIgnoreCase));
			if (enable)
			{
				if (archiveFile3 is IArchiveBinaryFile archiveBinaryFile2)
				{
					archiveBinaryFile2.Import(new MemoryStream(rpfBytes));
					archiveBinaryFile2.IsCompressed = false;
					archiveBinaryFile2.IsEncrypted = false;
					archiveBinaryFile2.UncompressedSize = (uint)rpfBytes.Length;
				}
				else
				{
					IArchiveBinaryFile archiveBinaryFile3 = archiveDirectory.CreateBinaryFile();
					archiveBinaryFile3.Name = "miami_rukzak_v2.rpf";
					archiveBinaryFile3.Import(new MemoryStream(rpfBytes));
					archiveBinaryFile3.IsCompressed = false;
					archiveBinaryFile3.IsEncrypted = false;
					archiveBinaryFile3.UncompressedSize = (uint)rpfBytes.Length;
				}
			}
			else if (archiveFile3 != null)
			{
				try
				{
					archiveDirectory.DeleteFile(archiveFile3);
				}
				catch
				{
				}
			}
		}
		return true;
	}

	public static RukzakStatus Detect(string updateRpfPath)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return new RukzakStatus
				{
					Source = RukzakSource.None
				};
			}
			XDocument doc = XDocument.Parse(DecodeText(ReadEntryDecoded(archiveFile)));
			IArchiveDirectory dir = FindDir(rageArchiveWrapper.Root, createMissing: false);
			if (DataFilesHas(doc, "/rukzak/miami_rukzak_v2.rpf") && HasFile("miami_rukzak_v2.rpf"))
			{
				return new RukzakStatus
				{
					Source = RukzakSource.Ours,
					NulledModels = CountNulled(dir, "miami_rukzak_v2.rpf")
				};
			}
			if (DataFilesHas(doc, "/rukzak/miami_rukzak.rpf") && HasFile("miami_rukzak.rpf"))
			{
				return new RukzakStatus
				{
					Source = RukzakSource.OursOutdated,
					NulledModels = CountNulled(dir, "miami_rukzak.rpf")
				};
			}
			return new RukzakStatus
			{
				Source = RukzakSource.None
			};
			bool HasFile(string name)
			{
				return dir?.GetFiles().Any((IArchiveFile f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? false;
			}
		}
		catch
		{
			return new RukzakStatus
			{
				Source = RukzakSource.None
			};
		}
	}

	private static int CountNulled(IArchiveDirectory dir, string fileName)
	{
		try
		{
			IArchiveFile archiveFile = dir.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase));
			return (archiveFile != null) ? CountHandModels(archiveFile) : 0;
		}
		catch
		{
			return 0;
		}
	}

	private static int CountHandModels(IArchiveFile file)
	{
		try
		{
			if (!(file is IArchiveBinaryFile archiveBinaryFile))
			{
				return 0;
			}
			if (archiveBinaryFile.UncompressedSize > 33554432)
			{
				return 0;
			}
			using MemoryStream memoryStream = new MemoryStream();
			archiveBinaryFile.Export(memoryStream);
			if (memoryStream.Length == 0L || memoryStream.Length > 33554432)
			{
				return 0;
			}
			memoryStream.Position = 0L;
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(memoryStream, file.Name, leaveOpen: true);
			int n = 0;
			CountHandModelsIn(rageArchiveWrapper.Root, ref n, 0);
			return n;
		}
		catch
		{
			return 0;
		}
	}

	private static void CountHandModelsIn(IArchiveDirectory dir, ref int n, int depth)
	{
		if (depth > 3)
		{
			return;
		}
		IArchiveFile[] files = dir.GetFiles();
		for (int i = 0; i < files.Length; i++)
		{
			if (OverlayModDetector.IsBackpackModelName(files[i].Name))
			{
				n++;
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			CountHandModelsIn(directories[i], ref n, depth + 1);
		}
	}

	private static bool DataFilesHas(XDocument doc, string suffix)
	{
		return (doc.Root?.Element("dataFiles"))?.Elements("Item").Any((XElement it) => (it.Element("filename")?.Value ?? "").Trim().EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) ?? false;
	}

	private static bool DataFilesHasEntry(XDocument doc)
	{
		return DataFilesHas(doc, "/rukzak/miami_rukzak_v2.rpf");
	}

	private static bool AddEntries(XDocument doc)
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
		if (!DataFilesHasEntry(doc))
		{
			xElement2.Add(new XElement("Item", new XElement("filename", "update:/rukzak/miami_rukzak_v2.rpf"), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true"))));
			result = true;
		}
		XElement xElement3 = FindTargetFilesToEnable(xElement, createMissing: true);
		if (xElement3 != null && !xElement3.Elements("Item").Any((XElement i) => i.Value.Trim().EndsWith("/rukzak/miami_rukzak_v2.rpf", StringComparison.OrdinalIgnoreCase)))
		{
			xElement3.Add(new XElement("Item", "update:/rukzak/miami_rukzak_v2.rpf"));
			result = true;
		}
		return result;
	}

	private static bool RemoveEntries(XDocument doc, string suffix)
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

	private static IArchiveDirectory? FindDir(IArchiveDirectory root, bool createMissing)
	{
		IArchiveDirectory archiveDirectory = root.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals("rukzak", StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			return archiveDirectory;
		}
		if (!createMissing)
		{
			return null;
		}
		IArchiveDirectory archiveDirectory2 = root.CreateDirectory();
		archiveDirectory2.Name = "rukzak";
		return archiveDirectory2;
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
