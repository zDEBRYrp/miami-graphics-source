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

public static class ProstrelService
{
	public const string FileName = "prostrel_cpt.rpf";

	public const string EnableItem = "update:/prostrel_cpt.rpf";

	public const string TargetChangeSet = "CCS_TITLE_UPDATE_STREAMING";

	private const string RootName = "CDataFileMgr__ContentsOfDataFileXml";

	private static bool IsOurEntry(string value)
	{
		return string.Equals(value.Trim().Replace('\\', '/'), "update:/prostrel_cpt.rpf", StringComparison.OrdinalIgnoreCase);
	}

	public static bool Apply(string updateRpfPath, byte[] packBytes)
	{
		if (packBytes == null || packBytes.Length == 0)
		{
			throw new ArgumentException("prostrel_cpt.rpf bytes empty", "packBytes");
		}
		return Mutate(updateRpfPath, enable: true, packBytes);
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
			bool flag = DataFilesHasEntry(XDocument.Parse(DecodeText(ReadEntryDecoded(archiveFile))));
			bool flag2 = rageArchiveWrapper.Root.GetFiles().Any((IArchiveFile f) => f.Name.Equals("prostrel_cpt.rpf", StringComparison.OrdinalIgnoreCase));
			return flag & flag2;
		}
		catch
		{
			return false;
		}
	}

	private static bool Mutate(string updateRpfPath, bool enable, byte[]? packBytes)
	{
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		IArchiveFile? archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) ?? throw UpdateRpfContentXml.Missing(rageArchiveWrapper.Root);
		XDocument doc = XDocument.Parse(DecodeText(ReadEntryDecoded(archiveFile)));
		if (enable)
		{
			AddEntries(doc);
		}
		else
		{
			RemoveEntries(doc);
		}
		if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
		{
			byte[] array = SerializeXml(doc);
			archiveBinaryFile.Import(new MemoryStream(array));
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.UncompressedSize = (uint)array.Length;
		}
		IArchiveFile archiveFile2 = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("prostrel_cpt.rpf", StringComparison.OrdinalIgnoreCase));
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
				IArchiveBinaryFile archiveBinaryFile3 = rageArchiveWrapper.Root.CreateBinaryFile();
				archiveBinaryFile3.Name = "prostrel_cpt.rpf";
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
				rageArchiveWrapper.Root.DeleteFile(archiveFile2);
			}
			catch
			{
			}
		}
		rageArchiveWrapper.Flush();
		return true;
	}

	private static bool DataFilesHasEntry(XDocument doc)
	{
		return (doc.Root?.Element("dataFiles"))?.Elements("Item").Any((XElement it) => IsOurEntry(it.Element("filename")?.Value ?? "")) ?? false;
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
			xElement2.Add(new XElement("Item", new XElement("filename", "update:/prostrel_cpt.rpf"), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true"))));
			result = true;
		}
		XElement xElement3 = FindTargetFilesToEnable(xElement, createMissing: true);
		if (xElement3 != null && !xElement3.Elements("Item").Any((XElement i) => IsOurEntry(i.Value)))
		{
			xElement3.Add(new XElement("Item", "update:/prostrel_cpt.rpf"));
			result = true;
		}
		return result;
	}

	private static bool RemoveEntries(XDocument doc)
	{
		XElement root = doc.Root;
		if (root == null)
		{
			return false;
		}
		bool result = false;
		foreach (XElement item in root.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
		{
			if (IsOurEntry(item.Element("filename")?.Value ?? ""))
			{
				item.Remove();
				result = true;
			}
		}
		foreach (XElement item2 in root.Descendants("filesToEnable").ToList())
		{
			foreach (XElement item3 in item2.Elements("Item").ToList())
			{
				if (IsOurEntry(item3.Value))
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
