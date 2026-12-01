using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Parser;

public class ContentXmlAnalyzer
{
	private static readonly HashSet<string> DefaultFilesToEnable = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "x64/patch/anim/expressions.rpf", "x64/patch/anim/networkdefs.rpf", "x64/data/cdimages/scaleform_generic.rpf", "x64/data/cdimages/scaleform_generic_2.rpf", "x64/patch/data/cdimages/scaleform_minigames.rpf", "x64/patch/data/cdimages/scaleform_minimap.rpf", "x64/patch/data/cdimages/scaleform_web.rpf", "x64/patch/data/effects/ptfx.rpf" };

	public ContentXmlInfo AnalyzeFromArchive(IArchiveDirectory moddedRoot)
	{
		ContentXmlInfo contentXmlInfo = new ContentXmlInfo();
		IArchiveFile archiveFile = moddedRoot.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile == null)
		{
			Console.WriteLine("[ContentXmlAnalyzer] content.xml не найден в корне modded archive");
			return contentXmlInfo;
		}
		try
		{
			byte[] realFileBytes = GetRealFileBytes(archiveFile);
			if (realFileBytes == null || realFileBytes.Length == 0)
			{
				Console.WriteLine("[ContentXmlAnalyzer] content.xml пустой после извлечения");
				contentXmlInfo.ParseError = "content.xml присутствует, но пуст после извлечения";
				return contentXmlInfo;
			}
			string text = DecodeXmlText(realFileBytes);
			if (string.IsNullOrWhiteSpace(text))
			{
				Console.WriteLine("[ContentXmlAnalyzer] content.xml не удалось декодировать в текст");
				contentXmlInfo.ParseError = "content.xml не удалось декодировать (неизвестная кодировка/битые байты)";
				DumpBrokenXml(realFileBytes);
				return contentXmlInfo;
			}
			text = text.Replace("\0", "");
			List<string> list = (from x in XDocument.Parse(text).Descendants("filesToEnable").Elements("Item")
				select x.Value).ToList();
			Console.WriteLine($"[ContentXmlAnalyzer] Найдено записей filesToEnable: {list.Count}");
			foreach (string item2 in list)
			{
				string item = NormalizeFilesToEnablePath(item2);
				contentXmlInfo.AllFilesToEnable.Add(item);
				if (DefaultFilesToEnable.Contains(item))
				{
					contentXmlInfo.DefaultRpfs.Add(item);
				}
				else
				{
					contentXmlInfo.CustomRpfs.Add(item);
				}
			}
			contentXmlInfo.AllFilesToEnable = contentXmlInfo.AllFilesToEnable.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			contentXmlInfo.DefaultRpfs = contentXmlInfo.DefaultRpfs.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			contentXmlInfo.CustomRpfs = contentXmlInfo.CustomRpfs.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			Console.WriteLine($"[ContentXmlAnalyzer] Default RPFs: {contentXmlInfo.DefaultRpfs.Count}, Custom RPFs: {contentXmlInfo.CustomRpfs.Count}");
		}
		catch (Exception ex)
		{
			Console.WriteLine("[ContentXmlAnalyzer] Ошибка чтения content.xml: " + ex.Message);
			contentXmlInfo.ParseError = "content.xml повреждён: " + ex.Message;
			try
			{
				using MemoryStream memoryStream = new MemoryStream();
				archiveFile.Export(memoryStream);
				DumpBrokenXml(memoryStream.ToArray());
			}
			catch
			{
			}
		}
		return contentXmlInfo;
	}

	public static byte[] GetRealFileBytes(IArchiveFile file)
	{
		if (file is IArchiveBinaryFile archiveBinaryFile)
		{
			using MemoryStream memoryStream = new MemoryStream();
			archiveBinaryFile.Export(memoryStream);
			byte[] array = memoryStream.ToArray();
			if (archiveBinaryFile.IsEncrypted)
			{
				uint num = (uint)((int)GTA5Hash.CalculateHash(archiveBinaryFile.Name) + (int)archiveBinaryFile.UncompressedSize + 61) % 101u;
				byte[] array2 = GTA5Constants.PC_NG_KEYS[num];
				if (array2 != null && array2.Length != 0)
				{
					array = GTA5Crypto.Decrypt(array, array2);
				}
				else
				{
					Console.WriteLine($"[ContentXmlAnalyzer] WARN: Нет NG ключа для {archiveBinaryFile.Name} (idx={num})");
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

	private string DecodeXmlText(byte[] bytes)
	{
		if (bytes == null || bytes.Length == 0)
		{
			return null;
		}
		using (MemoryStream stream = new MemoryStream(bytes))
		{
			using StreamReader streamReader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
			string text = streamReader.ReadToEnd();
			if (LooksLikeXml(text))
			{
				return text;
			}
		}
		string text2 = Encoding.UTF8.GetString(bytes);
		if (LooksLikeXml(text2))
		{
			return text2;
		}
		string text3 = Encoding.Unicode.GetString(bytes);
		if (LooksLikeXml(text3))
		{
			return text3;
		}
		string text4 = Encoding.BigEndianUnicode.GetString(bytes);
		if (LooksLikeXml(text4))
		{
			return text4;
		}
		return null;
	}

	private bool LooksLikeXml(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return false;
		}
		string text2 = text.TrimStart('\ufeff', '\0', ' ', '\t', '\r', '\n');
		if (text2.StartsWith("<"))
		{
			if (!text2.Contains("<content") && !text2.Contains("<filesToEnable"))
			{
				return text2.Contains("<?xml");
			}
			return true;
		}
		return false;
	}

	private string NormalizeFilesToEnablePath(string xmlItemPath)
	{
		string text = xmlItemPath.Trim();
		text = text.Replace("update:/%PLATFORM%/", "x64/", StringComparison.OrdinalIgnoreCase);
		text = text.Replace("\\", "/");
		if (text.StartsWith("update:/", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring("update:/".Length);
		}
		while (text.Contains("//"))
		{
			text = text.Replace("//", "/");
		}
		return text.Trim('/');
	}

	private void DumpBrokenXml(byte[] bytes)
	{
		try
		{
			string text = Path.Combine(WorkDirDefaults.ResultBaseDir, "_debug");
			Directory.CreateDirectory(text);
			string text2 = Path.Combine(text, "content_raw.bin");
			File.WriteAllBytes(text2, bytes);
			Console.WriteLine("[ContentXmlAnalyzer] RAW dump сохранён: " + text2);
		}
		catch
		{
		}
	}
}
