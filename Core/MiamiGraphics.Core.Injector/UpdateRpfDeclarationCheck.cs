using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Injector;

public static class UpdateRpfDeclarationCheck
{
	private const string ContentXmlEntry = "content.xml";

	public static DeclarationCheck Run(string updateRpfPath)
	{
		try
		{
			RageArchiveWrapper7 arc = RageArchiveWrapper7.OpenRead(updateRpfPath);
			try
			{
				if (!(arc.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile bin))
				{
					return new DeclarationCheck(Ok: false, Array.Empty<string>(), Array.Empty<string>(), "в корне update.rpf нет content.xml");
				}
				List<string> list = (from m in Regex.Matches(Encoding.UTF8.GetString(ReadEntryBytes(bin)), "update:/([^<\"\\s]+)", RegexOptions.IgnoreCase)
					select m.Groups[1].Value.Trim().TrimEnd('/').Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase) into p
					where p.Length > 0
					select p).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string p) => p, StringComparer.OrdinalIgnoreCase).ToList();
				List<string> list2 = list.Where((string p) => !EntryExists(arc.Root, p)).ToList();
				return new DeclarationCheck(list2.Count == 0, list, list2, "");
			}
			finally
			{
				if (arc != null)
				{
					((IDisposable)arc).Dispose();
				}
			}
		}
		catch (Exception ex)
		{
			return new DeclarationCheck(Ok: false, Array.Empty<string>(), Array.Empty<string>(), ex.GetType().Name + ": " + ex.Message);
		}
	}

	public static string? ReadContentXml(string updateRpfPath)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			return (rageArchiveWrapper.Root.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile bin) ? Encoding.UTF8.GetString(ReadEntryBytes(bin)) : null;
		}
		catch
		{
			return null;
		}
	}

	private static byte[] ReadEntryBytes(IArchiveBinaryFile bin)
	{
		using MemoryStream memoryStream = new MemoryStream();
		bin.Export(memoryStream);
		byte[] array = memoryStream.ToArray();
		if (bin.IsEncrypted)
		{
			uint num = (uint)((int)GTA5Hash.CalculateHash(bin.Name) + (int)bin.UncompressedSize + 61) % 101u;
			byte[][] pC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
			byte[] array2 = ((pC_NG_KEYS != null) ? pC_NG_KEYS[num] : null);
			if (array2 != null && array2.Length != 0)
			{
				array = GTA5Crypto.Decrypt(array, array2);
			}
		}
		if (bin.IsCompressed)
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

	private static bool EntryExists(IArchiveDirectory root, string relPath)
	{
		return EntryExists(root, relPath.Split('/', StringSplitOptions.RemoveEmptyEntries), 0);
	}

	private static bool EntryExists(IArchiveDirectory root, string[] parts, int from)
	{
		if (from >= parts.Length)
		{
			return false;
		}
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = from; i < parts.Length - 1; i++)
		{
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => (d.Name ?? "").Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 == null)
			{
				if (!(archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => (f.Name ?? "").Equals(parts[i], StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile nested) || !parts[i].EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
				{
					return false;
				}
				return NestedEntryExists(nested, parts, i + 1);
			}
			archiveDirectory = archiveDirectory2;
		}
		string leaf = parts[^1];
		if (archiveDirectory.GetFiles().Any((IArchiveFile f) => (f.Name ?? "").Equals(leaf, StringComparison.OrdinalIgnoreCase)))
		{
			return true;
		}
		if (archiveDirectory.GetDirectories().Any((IArchiveDirectory d) => (d.Name ?? "").Equals(leaf, StringComparison.OrdinalIgnoreCase)))
		{
			return true;
		}
		if (!leaf.Contains('.'))
		{
			return archiveDirectory.GetFiles().Any((IArchiveFile f) => Path.GetFileNameWithoutExtension(f.Name ?? "").Equals(leaf, StringComparison.OrdinalIgnoreCase));
		}
		return false;
	}

	private static bool NestedEntryExists(IArchiveBinaryFile nested, string[] parts, int from)
	{
		try
		{
			using MemoryStream stream = new MemoryStream(ReadEntryBytes(nested), writable: false);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, nested.Name, leaveOpen: true);
			return EntryExists(rageArchiveWrapper.Root, parts, from);
		}
		catch
		{
			return true;
		}
	}
}
