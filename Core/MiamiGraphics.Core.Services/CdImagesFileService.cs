using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using MiamiGraphics.Core.Injector;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class CdImagesFileService
{
	private static readonly string[] Dir = new string[3] { "x64", "models", "cdimages" };

	public static string Folder => string.Join("/", Dir);

	public static bool Drop(IArchiveDirectory root, string file)
	{
		bool result = false;
		string rel = OverlayPackService.RelPath(Folder, file);
		IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase));
		if (archiveFile != null)
		{
			XDocument xDocument = XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile)));
			if (((xDocument.Root?.Element("dataFiles")?.Elements("Item").Any((XElement it) => string.Equals(Update2Places.RelPath(it.Element("filename")?.Value), rel, StringComparison.OrdinalIgnoreCase)) == true) | (xDocument.Root?.Descendants("filesToEnable").SelectMany((XElement f) => f.Elements("Item")).Any((XElement i) => string.Equals(Update2Places.RelPath(i.Value), rel, StringComparison.OrdinalIgnoreCase)) ?? false)) && archiveFile is IArchiveBinaryFile archiveBinaryFile)
			{
				OverlayPackService.RemoveEntries(xDocument, rel);
				byte[] array = ZalazyService.SerializeXml(xDocument);
				archiveBinaryFile.Import(new MemoryStream(array));
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.UncompressedSize = (uint)array.Length;
				result = true;
			}
		}
		IArchiveDirectory archiveDirectory = root;
		string[] dir = Dir;
		foreach (string part in dir)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return result;
			}
		}
		IArchiveFile archiveFile2 = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(file, StringComparison.OrdinalIgnoreCase));
		if (archiveFile2 != null)
		{
			try
			{
				archiveDirectory.DeleteFile(archiveFile2);
				result = true;
			}
			catch
			{
			}
		}
		return result;
	}

	public static void Set(string updateRpfPath, string file, byte[]? bytes)
	{
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		if (SetOn(rageArchiveWrapper.Root, file, bytes))
		{
			rageArchiveWrapper.Flush();
		}
	}

	public static bool SetOn(IArchiveDirectory root, string file, byte[]? bytes, bool last = false)
	{
		if (bytes == null)
		{
			return Drop(root, file);
		}
		IArchiveFile archiveFile = root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) ?? throw UpdateRpfContentXml.Missing(root);
		XDocument doc = XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile)));
		string text = string.Join("/", Dir);
		string rel = OverlayPackService.RelPath(text, file);
		if (last)
		{
			OverlayPackService.RemoveEntries(doc, rel);
		}
		OverlayPackService.AddEntries(doc, text, file, UpdatePair.DeviceFor(root, text));
		byte[] array = ZalazyService.SerializeXml(doc);
		bool result = false;
		if (archiveFile is IArchiveBinaryFile archiveBinaryFile)
		{
			byte[] array2 = ZalazyService.ReadEntryDecoded(archiveFile);
			if (array2 == null || !array2.AsSpan().SequenceEqual(array))
			{
				archiveBinaryFile.Import(new MemoryStream(array));
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.UncompressedSize = (uint)array.Length;
				result = true;
			}
		}
		IArchiveDirectory archiveDirectory = root;
		string[] dir = Dir;
		foreach (string part in dir)
		{
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 == null)
			{
				archiveDirectory2 = archiveDirectory.CreateDirectory();
				archiveDirectory2.Name = part;
			}
			archiveDirectory = archiveDirectory2;
		}
		IArchiveFile archiveFile2 = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(file, StringComparison.OrdinalIgnoreCase));
		if (archiveFile2 != null)
		{
			byte[] array3 = ZalazyService.ReadEntryDecoded(archiveFile2);
			if (array3 != null && array3.AsSpan().SequenceEqual(bytes))
			{
				return result;
			}
		}
		IArchiveBinaryFile obj = (archiveFile2 as IArchiveBinaryFile) ?? archiveDirectory.CreateBinaryFile();
		obj.Name = file;
		obj.Import(new MemoryStream(bytes));
		obj.IsCompressed = false;
		obj.IsEncrypted = false;
		obj.UncompressedSize = (uint)bytes.Length;
		return true;
	}
}
