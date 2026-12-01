using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using CodeWalker.GameFiles;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Services;

public static class GreenZoneService
{
	public const string FileName = "gz.rpf";

	public const string FolderName = "green_zone";

	public const string EnableItem = "update:/green_zone/gz.rpf";

	public const string TargetChangeSet = "CCS_TITLE_UPDATE_STREAMING";

	private const string RootName = "CDataFileMgr__ContentsOfDataFileXml";

	private const string RelPath = "green_zone/gz.rpf";

	private const string LegacyFileName = "zz_rpf.rpf";

	private const string LegacyRelPath = "green_zone/zz_rpf.rpf";

	public const string DefaultColor = "#00FF00";

	public const double DefaultGlow = 3.0;

	public static bool TryParseColor(string? hex, out byte r, out byte g, out byte b)
	{
		return MatkaZonesService.TryParseColor(hex, out r, out g, out b);
	}

	internal static byte[] SolidDxt1(byte r, byte g, byte b)
	{
		ushort num = (ushort)(((r * 31 + 127) / 255 << 11) | ((g * 63 + 127) / 255 << 5) | ((b * 31 + 127) / 255));
		byte[] array = new byte[8] { 0, 0, 0, 0, 170, 170, 170, 170 };
		array[0] = (byte)num;
		array[1] = (byte)(num >> 8);
		array[2] = (byte)num;
		array[3] = (byte)(num >> 8);
		return array;
	}

	public static byte[] Recolor(byte[] pack, string? hex, double? opacity = null, double? glow = null)
	{
		if (pack == null || pack.Length == 0)
		{
			throw new ArgumentException("gz.rpf bytes empty", "pack");
		}
		opacity = ZoneLookMath.NormOpacity(opacity);
		glow = ZoneLookMath.NormGlow(glow, 3.0);
		bool flag = string.IsNullOrWhiteSpace(hex) || string.Equals(hex.Trim().TrimStart('#'), "#00FF00".TrimStart('#'), StringComparison.OrdinalIgnoreCase);
		if (flag && !opacity.HasValue && !glow.HasValue)
		{
			return pack;
		}
		byte r = 0;
		byte g = byte.MaxValue;
		byte b = 0;
		if (!flag && !TryParseColor(hex, out r, out g, out b))
		{
			throw new ArgumentException("bad color: " + hex, "hex");
		}
		string text = Path.Combine(Path.GetTempPath(), "mg_gz_" + Guid.NewGuid().ToString("N").Substring(0, 8));
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, "gz.rpf");
		try
		{
			File.WriteAllBytes(text2, pack);
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text2))
			{
				bool hasValue = opacity.HasValue;
				byte[] fullData = (hasValue ? MatkaZonesService.SolidDxt5(r, g, b, ZoneLookMath.AlphaOf(opacity)) : SolidDxt1(r, g, b));
				int num = 0;
				foreach (IArchiveResourceFile item in YdrFiles(rageArchiveWrapper.Root))
				{
					byte[] data;
					using (MemoryStream memoryStream = new MemoryStream())
					{
						item.Export(memoryStream);
						data = memoryStream.ToArray();
					}
					YdrFile ydrFile = new YdrFile();
					ydrFile.Load(data);
					Texture[] array = ydrFile.Drawable?.ShaderGroup?.TextureDictionary?.Textures?.data_items;
					if (array == null || array.Length == 0)
					{
						continue;
					}
					if (glow.HasValue)
					{
						double valueOrDefault = glow.GetValueOrDefault();
						ZoneLookMath.SetGlow(ydrFile, (float)valueOrDefault);
					}
					Texture[] array2 = array;
					foreach (Texture texture in array2)
					{
						if (texture != null)
						{
							texture.Width = 4;
							texture.Height = 4;
							texture.Depth = 1;
							texture.Stride = 4;
							texture.Levels = 1;
							texture.Format = (hasValue ? TextureFormat.D3DFMT_DXT5 : TextureFormat.D3DFMT_DXT1);
							texture.Data = new TextureData
							{
								FullData = fullData
							};
						}
					}
					item.Import(new MemoryStream(ydrFile.Save()));
					num++;
				}
				if (num == 0)
				{
					throw new InvalidDataException("gz.rpf has no .ydr with a texture");
				}
				rageArchiveWrapper.Flush();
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

	private static IEnumerable<IArchiveResourceFile> YdrFiles(IArchiveDirectory dir)
	{
		foreach (IArchiveResourceFile item in dir.GetFiles().OfType<IArchiveResourceFile>())
		{
			if (item.Name.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
			{
				yield return item;
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		foreach (IArchiveDirectory dir2 in directories)
		{
			foreach (IArchiveResourceFile item2 in YdrFiles(dir2))
			{
				yield return item2;
			}
		}
	}

	public static bool Apply(string updateRpfPath, byte[] gzRpfBytes)
	{
		if (gzRpfBytes == null || gzRpfBytes.Length == 0)
		{
			throw new ArgumentException("gz.rpf bytes empty", "gzRpfBytes");
		}
		return Mutate(updateRpfPath, enable: true, gzRpfBytes);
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
			bool flag2 = FindGreenZoneDir(rageArchiveWrapper.Root, createMissing: false)?.GetFiles().Any((IArchiveFile f) => f.Name.Equals("gz.rpf", StringComparison.OrdinalIgnoreCase)) ?? false;
			return flag & flag2;
		}
		catch
		{
			return false;
		}
	}

	private static bool Mutate(string updateRpfPath, bool enable, byte[]? gzRpfBytes)
	{
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		MutateOn(rageArchiveWrapper.Root, enable, gzRpfBytes);
		rageArchiveWrapper.Flush();
		return true;
	}

	public static bool MutateOn(IArchiveDirectory root, bool enable, byte[]? gzRpfBytes)
	{
		if (enable && (gzRpfBytes == null || gzRpfBytes.Length == 0))
		{
			throw new ArgumentException("gz.rpf bytes empty", "gzRpfBytes");
		}
		IArchiveFile? archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) ?? throw UpdateRpfContentXml.Missing(root);
		XDocument doc = XDocument.Parse(DecodeText(ReadEntryDecoded(archiveFile)));
		if (enable)
		{
			AddEntries(doc);
		}
		else
		{
			RemoveEntries(doc);
		}
		RemoveEntriesByPath(doc, "green_zone/zz_rpf.rpf");
		if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
		{
			byte[] array = SerializeXml(doc);
			archiveBinaryFile.Import(new MemoryStream(array));
			archiveBinaryFile.IsCompressed = false;
			archiveBinaryFile.IsEncrypted = false;
			archiveBinaryFile.UncompressedSize = (uint)array.Length;
		}
		IArchiveDirectory archiveDirectory = FindGreenZoneDir(root, enable);
		if (archiveDirectory == null)
		{
			if (enable)
			{
				throw new InvalidOperationException("green_zone directory could not be created in update.rpf.");
			}
		}
		else
		{
			IArchiveFile archiveFile2 = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("gz.rpf", StringComparison.OrdinalIgnoreCase));
			if (enable)
			{
				if (archiveFile2 is IArchiveBinaryFile archiveBinaryFile2)
				{
					archiveBinaryFile2.Import(new MemoryStream(gzRpfBytes));
					archiveBinaryFile2.IsCompressed = false;
					archiveBinaryFile2.IsEncrypted = false;
					archiveBinaryFile2.UncompressedSize = (uint)gzRpfBytes.Length;
				}
				else
				{
					IArchiveBinaryFile archiveBinaryFile3 = archiveDirectory.CreateBinaryFile();
					archiveBinaryFile3.Name = "gz.rpf";
					archiveBinaryFile3.Import(new MemoryStream(gzRpfBytes));
					archiveBinaryFile3.IsCompressed = false;
					archiveBinaryFile3.IsEncrypted = false;
					archiveBinaryFile3.UncompressedSize = (uint)gzRpfBytes.Length;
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
			IArchiveFile archiveFile3 = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("zz_rpf.rpf", StringComparison.OrdinalIgnoreCase));
			if (archiveFile3 != null)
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

	private static bool DataFilesHasEntry(XDocument doc)
	{
		return (doc.Root?.Element("dataFiles"))?.Elements("Item").Any((XElement it) => IsPath(it.Element("filename")?.Value, "green_zone/gz.rpf")) ?? false;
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
			xElement2.Add(new XElement("Item", new XElement("filename", "update:/green_zone/gz.rpf"), new XElement("fileType", "RPF_FILE"), new XElement("locked", new XAttribute("value", "true")), new XElement("disabled", new XAttribute("value", "true")), new XElement("persistent", new XAttribute("value", "true")), new XElement("overlay", new XAttribute("value", "true"))));
			result = true;
		}
		XElement xElement3 = FindTargetFilesToEnable(xElement, createMissing: true);
		if (xElement3 != null && !xElement3.Elements("Item").Any((XElement i) => IsPath(i.Value, "green_zone/gz.rpf")))
		{
			xElement3.Add(new XElement("Item", "update:/green_zone/gz.rpf"));
			result = true;
		}
		return result;
	}

	private static bool RemoveEntries(XDocument doc)
	{
		return RemoveEntriesByPath(doc, "green_zone/gz.rpf");
	}

	private static bool IsPath(string? value, string relPath)
	{
		return string.Equals(ZalazyService.UpdateRelPath(value), relPath, StringComparison.OrdinalIgnoreCase);
	}

	private static bool RemoveEntriesByPath(XDocument doc, string relPath)
	{
		XElement root = doc.Root;
		if (root == null)
		{
			return false;
		}
		bool result = false;
		foreach (XElement item in root.Element("dataFiles")?.Elements("Item").ToList() ?? new List<XElement>())
		{
			if (IsPath(item.Element("filename")?.Value, relPath))
			{
				item.Remove();
				result = true;
			}
		}
		foreach (XElement item2 in root.Descendants("filesToEnable").ToList())
		{
			foreach (XElement item3 in item2.Elements("Item").ToList())
			{
				if (IsPath(item3.Value, relPath))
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

	private static IArchiveDirectory? FindGreenZoneDir(IArchiveDirectory root, bool createMissing)
	{
		IArchiveDirectory archiveDirectory = root.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals("green_zone", StringComparison.OrdinalIgnoreCase));
		if (archiveDirectory != null)
		{
			return archiveDirectory;
		}
		if (!createMissing)
		{
			return null;
		}
		IArchiveDirectory archiveDirectory2 = root.CreateDirectory();
		archiveDirectory2.Name = "green_zone";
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
				uint num = (uint)((int)RageLib.GTA5.Cryptography.GTA5Hash.CalculateHash(archiveBinaryFile.Name) + (int)archiveBinaryFile.UncompressedSize + 61) % 101u;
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
