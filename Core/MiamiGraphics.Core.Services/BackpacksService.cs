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

public static class BackpacksService
{
	public enum BackpackSource
	{
		None,
		Ours,
		Foreign
	}

	public sealed class BackpackStatus
	{
		public BackpackSource Source { get; init; }

		public string? ForeignPath { get; init; }
	}

	public const string FileName = "miamibackpacks.rpf";

	public const string FolderName = "miamibackpacks";

	public const string EnableItem = "update:/miamibackpacks/miamibackpacks.rpf";

	public const string TargetChangeSet = "CCS_TITLE_UPDATE_STREAMING";

	private const string RootName = "CDataFileMgr__ContentsOfDataFileXml";

	private const string PathSuffix = "/miamibackpacks/miamibackpacks.rpf";

	private static readonly (string File, string Suffix)[] LegacyOverlays = new (string, string)[2]
	{
		("miami_rukzak_v2.rpf", "/rukzak/miami_rukzak_v2.rpf"),
		("miami_rukzak.rpf", "/rukzak/miami_rukzak.rpf")
	};

	private const string LegacyFolder = "rukzak";

	public static readonly string[] SignatureModels = new string[8] { "hand_017_u.ydd", "hand_018_u.ydd", "hand_095_u.ydd", "hand_097_u.ydd", "hand_103_u.ydd", "hand_104_u.ydd", "hand_105_u.ydd", "hand_110_u.ydd" };

	private static readonly string[] SignatureTexturePrefixes = new string[8] { "hand_diff_017_", "hand_diff_018_", "hand_diff_095_", "hand_diff_097_", "hand_diff_103_", "hand_diff_104_", "hand_diff_105_", "hand_diff_110_" };

	public static bool IsSignatureName(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}
		string[] signatureModels = SignatureModels;
		foreach (string value in signatureModels)
		{
			if (name.Equals(value, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		signatureModels = SignatureTexturePrefixes;
		foreach (string value2 in signatureModels)
		{
			if (name.StartsWith(value2, StringComparison.OrdinalIgnoreCase) && name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	public static bool Apply(string updateRpfPath, byte[] rpfBytes)
	{
		if (rpfBytes == null || rpfBytes.Length == 0)
		{
			throw new ArgumentException("miamibackpacks.rpf bytes empty", "rpfBytes");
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
			IArchiveDirectory archiveDirectory = FindDir(rageArchiveWrapper.Root, "miamibackpacks", createMissing: false);
			return DataFilesHas(doc, "/miamibackpacks/miamibackpacks.rpf") && (archiveDirectory?.GetFiles().Any((IArchiveFile f) => f.Name.Equals("miamibackpacks.rpf", StringComparison.OrdinalIgnoreCase)) ?? false);
		}
		catch
		{
			return false;
		}
	}

	public static BackpackStatus Detect(string gtaRootPath, string updateRpfPath)
	{
		if (IsApplied(updateRpfPath))
		{
			return new BackpackStatus
			{
				Source = BackpackSource.Ours
			};
		}
		try
		{
			List<string> list = PatchCustomizationSupport.FindInternalPathsDeepWhere(gtaRootPath, IsSignatureName, 1);
			if (list.Count > 0)
			{
				return new BackpackStatus
				{
					Source = BackpackSource.Foreign,
					ForeignPath = list[0]
				};
			}
		}
		catch
		{
		}
		return new BackpackStatus
		{
			Source = BackpackSource.None
		};
	}

	private static bool Mutate(string updateRpfPath, bool enable, byte[]? rpfBytes)
	{
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		IArchiveFile archiveFile = rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile == null)
		{
			throw UpdateRpfContentXml.Missing(rageArchiveWrapper.Root);
		}
		XDocument doc = XDocument.Parse(DecodeText(ReadEntryDecoded(archiveFile)));
		(string, string)[] legacyOverlays = LegacyOverlays;
		for (int num = 0; num < legacyOverlays.Length; num++)
		{
			string item = legacyOverlays[num].Item2;
			RemoveEntries(doc, item);
		}
		if (enable)
		{
			AddEntries(doc);
		}
		else
		{
			RemoveEntries(doc, "/miamibackpacks/miamibackpacks.rpf");
		}
		if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
		{
			byte[] array = SerializeXml(doc);
			archiveBinaryFile.Import(new MemoryStream(array));
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.UncompressedSize = (uint)array.Length;
		}
		IArchiveDirectory archiveDirectory = FindDir(rageArchiveWrapper.Root, "rukzak", createMissing: false);
		if (archiveDirectory != null)
		{
			legacyOverlays = LegacyOverlays;
			for (int num = 0; num < legacyOverlays.Length; num++)
			{
				(string, string) tuple = legacyOverlays[num];
				string name = tuple.Item1;
				IArchiveFile archiveFile2 = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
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
			}
		}
		IArchiveDirectory archiveDirectory2 = FindDir(rageArchiveWrapper.Root, "miamibackpacks", enable);
		if (archiveDirectory2 == null)
		{
			if (enable)
			{
				throw new InvalidOperationException("miamibackpacks directory could not be created in update.rpf.");
			}
		}
		else
		{
			IArchiveFile archiveFile3 = archiveDirectory2.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("miamibackpacks.rpf", StringComparison.OrdinalIgnoreCase));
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
					IArchiveBinaryFile archiveBinaryFile3 = archiveDirectory2.CreateBinaryFile();
					archiveBinaryFile3.Name = "miamibackpacks.rpf";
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
					archiveDirectory2.DeleteFile(archiveFile3);
				}
				catch
				{
				}
			}
		}
		rageArchiveWrapper.Flush();
		return true;
	}

	private static bool DataFilesHas(XDocument doc, string suffix)
	{
		return (doc.Root?.Element("dataFiles"))?.Elements("Item").Any((XElement it) => (it.Element("filename")?.Value ?? "").Trim().EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) ?? false;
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
		if (!DataFilesHas(doc, "/miamibackpacks/miamibackpacks.rpf"))
		{
			xElement2.Add(new XElement("Item", new XElement("filename", "update:/miamibackpacks/miamibackpacks.rpf"), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true"))));
			result = true;
		}
		XElement xElement3 = FindTargetFilesToEnable(xElement, createMissing: true);
		if (xElement3 != null && !xElement3.Elements("Item").Any((XElement i) => i.Value.Trim().EndsWith("/miamibackpacks/miamibackpacks.rpf", StringComparison.OrdinalIgnoreCase)))
		{
			xElement3.Add(new XElement("Item", "update:/miamibackpacks/miamibackpacks.rpf"));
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

	private static IArchiveDirectory? FindDir(IArchiveDirectory root, string name, bool createMissing)
	{
		IArchiveDirectory archiveDirectory = root.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			return archiveDirectory;
		}
		if (!createMissing)
		{
			return null;
		}
		IArchiveDirectory archiveDirectory2 = root.CreateDirectory();
		archiveDirectory2.Name = name;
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
