using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class DlcPatchService
{
	private static readonly string[] MetaDir = new string[2] { "common", "data" };

	private const string MetaFile = "ExtraTitleUpdateData.meta";

	private const string PatchRoot = "dlc_patch";

	public static void Set(string updateRpfPath, string dlc, string relPath, byte[]? bytes)
	{
		SetMany(updateRpfPath, dlc, new (string, byte[])[1] { (relPath, bytes) });
	}

	public static void SetMany(string updateRpfPath, string dlc, IReadOnlyList<(string relPath, byte[]? bytes)> files)
	{
		if (!File.Exists(updateRpfPath))
		{
			throw new FileNotFoundException("update.rpf not found", updateRpfPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		bool flag = false;
		bool flag2 = false;
		foreach (var file in files)
		{
			string item = file.relPath;
			byte[] item2 = file.bytes;
			string[] parts = item.Replace('\\', '/').Trim('/').Split('/');
			flag2 |= item2 != null;
			IArchiveDirectory archiveDirectory = Walk(rageArchiveWrapper.Root, new string[2] { "dlc_patch", dlc }.Concat(parts[..^1]), item2 != null);
			if (archiveDirectory == null)
			{
				continue;
			}
			IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
			if (item2 == null || archiveFile == null || !OverlayPackService.StoredAs(archiveFile, item2))
			{
				if (item2 != null)
				{
					IArchiveBinaryFile obj = (archiveFile as IArchiveBinaryFile) ?? archiveDirectory.CreateBinaryFile();
					obj.Name = parts[^1];
					obj.Import(new MemoryStream(item2));
					obj.IsCompressed = false;
					obj.IsEncrypted = false;
					obj.UncompressedSize = (uint)item2.Length;
					flag = true;
				}
				else if (archiveFile != null)
				{
					archiveDirectory.DeleteFile(archiveFile);
					flag = true;
				}
			}
		}
		IArchiveFile archiveFile2 = Walk(rageArchiveWrapper.Root, MetaDir, create: false)?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("ExtraTitleUpdateData.meta", StringComparison.OrdinalIgnoreCase));
		if (archiveFile2 is IArchiveBinaryFile archiveBinaryFile)
		{
			XDocument doc = XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile2)));
			bool keep = flag2 || HasFiles(Walk(rageArchiveWrapper.Root, new string[2] { "dlc_patch", dlc }, create: false));
			if (SetMount(doc, dlc, keep))
			{
				byte[] array = Serialize(doc);
				archiveBinaryFile.Import(new MemoryStream(array));
				archiveBinaryFile.IsCompressed = false;
				archiveBinaryFile.IsEncrypted = false;
				archiveBinaryFile.UncompressedSize = (uint)array.Length;
				flag = true;
			}
		}
		else if (flag2)
		{
			throw new InvalidOperationException(string.Join("/", MetaDir) + "/ExtraTitleUpdateData.meta not found in update.rpf");
		}
		if (flag)
		{
			rageArchiveWrapper.Flush();
		}
	}

	public static bool IsApplied(string updateRpfPath, string dlc, string relPath)
	{
		try
		{
			string[] parts = relPath.Replace('\\', '/').Trim('/').Split('/');
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			IArchiveDirectory? archiveDirectory = Walk(rageArchiveWrapper.Root, new string[2] { "dlc_patch", dlc }.Concat(parts[..^1]), create: false);
			if (archiveDirectory == null || !archiveDirectory.GetFiles().Any((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)))
			{
				return false;
			}
			IArchiveFile archiveFile = Walk(rageArchiveWrapper.Root, MetaDir, create: false)?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("ExtraTitleUpdateData.meta", StringComparison.OrdinalIgnoreCase));
			if (archiveFile == null)
			{
				return false;
			}
			return FindMount(XDocument.Parse(ZalazyService.DecodeText(ZalazyService.ReadEntryDecoded(archiveFile))), dlc) != null;
		}
		catch
		{
			return false;
		}
	}

	private static string Device(string dlc)
	{
		return "dlc_" + dlc + ":/";
	}

	private static string MountPath(string dlc)
	{
		return $"update:/{"dlc_patch"}/{dlc}/";
	}

	private static XElement? FindMount(XDocument doc, string dlc)
	{
		return doc.Root?.Element("Mounts")?.Elements("Item").FirstOrDefault((XElement it) => string.Equals(it.Element("deviceName")?.Value.Trim(), Device(dlc), StringComparison.OrdinalIgnoreCase));
	}

	internal static bool SetMount(XDocument doc, string dlc, bool keep)
	{
		XElement xElement = doc.Root ?? throw new InvalidOperationException("ExtraTitleUpdateData.meta has no root.");
		XElement xElement2 = FindMount(doc, dlc);
		if (keep)
		{
			if (xElement2 != null)
			{
				return false;
			}
			XElement xElement3 = xElement.Element("Mounts");
			if (xElement3 == null)
			{
				xElement3 = new XElement("Mounts");
				xElement.Add(xElement3);
			}
			xElement3.Add(new XElement("Item", new XAttribute("type", "SExtraTitleUpdateMount"), new XElement("deviceName", Device(dlc)), new XElement("path", MountPath(dlc))));
			return true;
		}
		if (xElement2 == null || !string.Equals(xElement2.Element("path")?.Value.Trim(), MountPath(dlc), StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		xElement2.Remove();
		return true;
	}

	private static bool HasFiles(IArchiveDirectory? dir)
	{
		if (dir != null)
		{
			if (!dir.GetFiles().Any())
			{
				return dir.GetDirectories().Any(HasFiles);
			}
			return true;
		}
		return false;
	}

	private static IArchiveDirectory? Walk(IArchiveDirectory root, IEnumerable<string> path, bool create)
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

	private static byte[] Serialize(XDocument doc)
	{
		return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n\n" + doc.Root.ToString().Replace("\r\n", "\n") + "\n");
	}
}
