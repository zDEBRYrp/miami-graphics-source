using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.GunSounds;

internal static class GunSoundArchives
{
	public sealed class NestedHolder : IDisposable
	{
		public readonly List<RageArchiveWrapper7> Items = new List<RageArchiveWrapper7>();

		public void Dispose()
		{
			for (int num = Items.Count - 1; num >= 0; num--)
			{
				try
				{
					Items[num].Dispose();
				}
				catch
				{
				}
			}
			Items.Clear();
		}
	}

	public static RageArchiveWrapper7 OpenRead(string path)
	{
		FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		try
		{
			return RageArchiveWrapper7.Open(fileStream, Path.GetFileName(path));
		}
		catch
		{
			fileStream.Dispose();
			throw;
		}
	}

	public static IArchiveDirectory? Dir(IArchiveDirectory root, string path)
	{
		IArchiveDirectory archiveDirectory = root;
		string[] array = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		foreach (string p in array)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(p, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		return archiveDirectory;
	}

	public static IArchiveFile? File(IArchiveDirectory root, string path)
	{
		int num = path.LastIndexOf('/');
		IArchiveDirectory? obj = ((num < 0) ? root : Dir(root, path.Substring(0, num)));
		string text;
		if (num >= 0)
		{
			int num2 = num + 1;
			text = path.Substring(num2, path.Length - num2);
		}
		else
		{
			text = path;
		}
		string name = text;
		return obj?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
	}

	public static List<(string path, IArchiveFile file)> List(IArchiveDirectory root, string prefix = "")
	{
		List<(string, IArchiveFile)> list = new List<(string, IArchiveFile)>();
		IArchiveFile[] files = root.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			list.Add((prefix + archiveFile.Name, archiveFile));
		}
		IArchiveDirectory[] directories = root.GetDirectories();
		foreach (IArchiveDirectory archiveDirectory in directories)
		{
			list.AddRange(List(archiveDirectory, prefix + archiveDirectory.Name + "/"));
		}
		return list;
	}

	public static byte[] Read(IArchiveFile f)
	{
		return RukzakService.ReadEntryDecoded(f);
	}

	public static string? TryReadText(IArchiveDirectory root, string path)
	{
		IArchiveFile archiveFile = File(root, path);
		if (archiveFile != null)
		{
			return DecodeXmlText(Read(archiveFile));
		}
		return null;
	}

	public static string DecodeXmlText(byte[] bytes)
	{
		string text = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true).ReadToEnd();
		if (!text.TrimStart('\ufeff', ' ', '\t', '\r', '\n').StartsWith("<"))
		{
			text = Encoding.Unicode.GetString(bytes);
		}
		int num = text.IndexOf('<');
		if (num <= 0)
		{
			return text;
		}
		string text2 = text;
		int num2 = num;
		return text2.Substring(num2, text2.Length - num2);
	}

	public static IArchiveDirectory? OpenNestedRoot(IArchiveDirectory root, string path, NestedHolder holder)
	{
		IArchiveDirectory archiveDirectory = root;
		string[] array = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		foreach (string seg in array)
		{
			IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory x) => x.Name.Equals(seg, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory2 != null)
			{
				archiveDirectory = archiveDirectory2;
				continue;
			}
			IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(seg, StringComparison.OrdinalIgnoreCase));
			if (!(archiveFile is IArchiveBinaryFile archiveBinaryFile) || !seg.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(archiveBinaryFile.GetStream(), archiveFile.Name, leaveOpen: true);
			holder.Items.Add(rageArchiveWrapper);
			archiveDirectory = rageArchiveWrapper.Root;
		}
		return archiveDirectory;
	}

	public static byte[]? TryRead(GunSoundArchiveRef where)
	{
		try
		{
			if (!global::System.IO.File.Exists(where.Disk))
			{
				return null;
			}
			using RageArchiveWrapper7 rageArchiveWrapper = OpenRead(where.Disk);
			using NestedHolder holder = new NestedHolder();
			int num = where.Inner.LastIndexOf('/');
			IArchiveDirectory archiveDirectory = ((num < 0) ? rageArchiveWrapper.Root : OpenNestedRoot(rageArchiveWrapper.Root, where.Inner.Substring(0, num), holder));
			if (archiveDirectory == null)
			{
				return null;
			}
			string text;
			if (num >= 0)
			{
				string inner = where.Inner;
				int num2 = num + 1;
				text = inner.Substring(num2, inner.Length - num2);
			}
			else
			{
				text = where.Inner;
			}
			string name = text;
			IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
			return (archiveFile == null) ? null : Read(archiveFile);
		}
		catch
		{
			return null;
		}
	}
}
