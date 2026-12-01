using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using MiamiGraphics.Core.Services.CoreRedux;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services;

public static class SyntheticArmorRpfBuilder
{
	public sealed class FileEntry
	{
		public string FileName { get; set; }

		public byte[] FileBytes { get; set; }

		public bool IsResource { get; set; }
	}

	public const string RootFolder = "";

	public static bool Build(string outPath, string subDirName, IList<FileEntry> entries)
	{
		if (string.IsNullOrWhiteSpace(subDirName))
		{
			throw new ArgumentException("subDirName required");
		}
		if (entries == null || entries.Count == 0)
		{
			throw new ArgumentException("at least one entry required");
		}
		Dictionary<string, IList<FileEntry>> folders = new Dictionary<string, IList<FileEntry>>(StringComparer.OrdinalIgnoreCase) { [subDirName] = entries };
		return BuildMulti(outPath, folders);
	}

	public static bool BuildRoot(string outPath, IList<FileEntry> entries)
	{
		if (entries == null || entries.Count == 0)
		{
			throw new ArgumentException("at least one entry required");
		}
		return BuildMulti(outPath, new Dictionary<string, IList<FileEntry>> { [""] = entries });
	}

	public static bool BuildMulti(string outPath, IDictionary<string, IList<FileEntry>> folders)
	{
		if (SoundWearShadow.Off("wear.pack"))
		{
			return BuildMultiInner(outPath, folders);
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			bool flag = BuildMultiInner(outPath, folders);
			SoundWearShadow.Pack(outPath, folders, flag ? null : "false", stopwatch.ElapsedMilliseconds);
			return flag;
		}
		catch (Exception ex)
		{
			if (folders != null)
			{
				SoundWearShadow.Pack(outPath ?? "", folders, ex.GetType().Name + ": " + ex.Message, stopwatch.ElapsedMilliseconds);
			}
			throw;
		}
	}

	private static bool BuildMultiInner(string outPath, IDictionary<string, IList<FileEntry>> folders)
	{
		if (string.IsNullOrWhiteSpace(outPath))
		{
			throw new ArgumentException("outPath required");
		}
		if (folders == null || folders.Count == 0)
		{
			throw new ArgumentException("at least one folder required");
		}
		string directoryName = Path.GetDirectoryName(outPath);
		if (!string.IsNullOrEmpty(directoryName))
		{
			Directory.CreateDirectory(directoryName);
		}
		if (File.Exists(outPath))
		{
			File.Delete(outPath);
		}
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Create(outPath);
		rageArchiveWrapper.FileName = Path.GetFileName(outPath);
		rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
		int num = 0;
		foreach (KeyValuePair<string, IList<FileEntry>> folder in folders)
		{
			string key = folder.Key;
			IList<FileEntry> value = folder.Value;
			if ((key != "" && string.IsNullOrWhiteSpace(key)) || value == null || value.Count == 0)
			{
				continue;
			}
			IArchiveDirectory archiveDirectory = rageArchiveWrapper.Root;
			if (key != "")
			{
				archiveDirectory = rageArchiveWrapper.Root.CreateDirectory();
				archiveDirectory.Name = key;
			}
			foreach (FileEntry item in value)
			{
				if (item == null || item.FileBytes == null || item.FileBytes.Length == 0)
				{
					continue;
				}
				if (item.IsResource)
				{
					IArchiveResourceFile archiveResourceFile = archiveDirectory.CreateResourceFile();
					archiveResourceFile.Name = item.FileName;
					using MemoryStream stream = new MemoryStream(item.FileBytes);
					archiveResourceFile.Import(stream);
				}
				else
				{
					IArchiveBinaryFile archiveBinaryFile = archiveDirectory.CreateBinaryFile();
					archiveBinaryFile.Name = item.FileName;
					using MemoryStream stream2 = new MemoryStream(item.FileBytes);
					archiveBinaryFile.Import(stream2);
				}
				num++;
			}
		}
		if (num == 0)
		{
			throw new ArgumentException("no non-empty entries to pack");
		}
		rageArchiveWrapper.Flush();
		return true;
	}

	public static bool IsRageResourceByExt(string fileName)
	{
		if (string.IsNullOrEmpty(fileName))
		{
			return false;
		}
		string text = Path.GetExtension(fileName).ToLowerInvariant();
		if (text != null)
		{
			int length = text.Length;
			if (length != 4)
			{
				if (length == 5 && text == ".ymap")
				{
					goto IL_01f0;
				}
			}
			else
			{
				switch (text[2])
				{
				case 'd':
					break;
				case 't':
					goto IL_00c6;
				case 'c':
					goto IL_00db;
				case 'b':
					goto IL_00f0;
				case 'n':
					goto IL_0115;
				case 'p':
					goto IL_014a;
				case 'v':
					goto IL_016f;
				case 'w':
					goto IL_017e;
				case 'l':
					goto IL_018d;
				case 'f':
					goto IL_019c;
				case 'm':
					goto IL_01b8;
				case 'e':
					goto IL_01d4;
				default:
					goto IL_01f4;
				}
				if (text == ".ydd" || text == ".ydr")
				{
					goto IL_01f0;
				}
			}
		}
		goto IL_01f4;
		IL_018d:
		if (text == ".yld")
		{
			goto IL_01f0;
		}
		goto IL_01f4;
		IL_019c:
		if (text == ".yfd" || text == ".yft")
		{
			goto IL_01f0;
		}
		goto IL_01f4;
		IL_01b8:
		if (text == ".ymf" || text == ".ymt")
		{
			goto IL_01f0;
		}
		goto IL_01f4;
		IL_01d4:
		if (text == ".yed")
		{
			goto IL_01f0;
		}
		goto IL_01f4;
		IL_01f0:
		return true;
		IL_00c6:
		if (text == ".ytd")
		{
			goto IL_01f0;
		}
		goto IL_01f4;
		IL_00db:
		if (text == ".ycd")
		{
			goto IL_01f0;
		}
		goto IL_01f4;
		IL_00f0:
		if (text == ".ybd" || text == ".ybn")
		{
			goto IL_01f0;
		}
		goto IL_01f4;
		IL_017e:
		if (text == ".ywr")
		{
			goto IL_01f0;
		}
		goto IL_01f4;
		IL_0115:
		switch (text)
		{
		case ".ynd":
		case ".ynv":
		case ".ynn":
			break;
		default:
			goto IL_01f4;
		}
		goto IL_01f0;
		IL_014a:
		if (text == ".ypt" || text == ".ypd")
		{
			goto IL_01f0;
		}
		goto IL_01f4;
		IL_01f4:
		return false;
		IL_016f:
		if (text == ".yvr")
		{
			goto IL_01f0;
		}
		goto IL_01f4;
	}
}
