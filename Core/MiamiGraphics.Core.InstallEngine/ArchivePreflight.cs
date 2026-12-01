using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.System;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.InstallEngine;

public static class ArchivePreflight
{
	public const int BombRatio = 200;

	private const long BombMinBytes = 67108864L;

	public static string? NestedArchiveOf(string normalizedPath)
	{
		int num = normalizedPath.IndexOf(".rpf/", StringComparison.Ordinal);
		if (num >= 0)
		{
			return normalizedPath.Substring(0, num + 4);
		}
		return null;
	}

	public static InstallRefusal? CheckOperations(IArchiveIndex index, IEnumerable<ArchiveOperation> operations, string? archiveName = null)
	{
		List<(string Entry, string Raw, EntryAction Action)> list = operations.Select((ArchiveOperation o) => (Entry: PackageTrust.Normalize(o.Entry), Raw: o.Entry, Action: o.Action)).ToList();
		HashSet<string> hashSet = new HashSet<string>(from o in list.Where(((string Entry, string Raw, EntryAction Action) o) =>
			{
				EntryAction item = o.Action;
				return (item == EntryAction.Import || item == EntryAction.Upsert) ? true : false;
			})
			select o.Entry, StringComparer.Ordinal);
		foreach (var item2 in list)
		{
			InstallRefusal installRefusal = PackageTrust.CheckName(item2.Raw);
			if ((object)installRefusal != null)
			{
				return installRefusal;
			}
			string text = NestedArchiveOf(item2.Entry);
			if (text != null && !hashSet.Contains(text) && index.Contains(text) == false)
			{
				return new InstallRefusal("parentMissing", item2.Raw, archiveName ?? text);
			}
			bool? flag = index.Contains(item2.Entry);
			if (!flag.HasValue)
			{
				continue;
			}
			switch (item2.Action)
			{
			case EntryAction.Import:
				if (flag == true)
				{
					return new InstallRefusal("entryExists", item2.Raw, archiveName);
				}
				break;
			case EntryAction.Replace:
			case EntryAction.Delete:
				if (flag == false)
				{
					return new InstallRefusal("entryMissing", item2.Raw, archiveName);
				}
				break;
			}
		}
		return null;
	}

	public static InstallRefusal? CheckTargetRpf(string rpfPath, IEnumerable<ArchiveOperation> operations)
	{
		string fileName = Path.GetFileName(rpfPath);
		if (!File.Exists(rpfPath))
		{
			return new InstallRefusal("archiveCorrupt", fileName, "missing");
		}
		if (RpfUndoLog.HasPending(rpfPath))
		{
			return new InstallRefusal("targetBusy", fileName);
		}
		RpfPlainIndex index;
		try
		{
			index = RpfPlainIndex.Read(rpfPath);
		}
		catch (IOException ex) when (IsSharingViolation(ex))
		{
			return new InstallRefusal("targetBusy", fileName);
		}
		catch (Exception ex2)
		{
			return new InstallRefusal("archiveCorrupt", fileName, ex2.GetType().Name);
		}
		return CheckOperations(index, operations, fileName);
	}

	private static bool IsSharingViolation(IOException ex)
	{
		int num = ex.HResult & 0xFFFF;
		if ((uint)(num - 32) <= 1u)
		{
			return true;
		}
		return false;
	}

	public static InstallRefusal? CheckGunpackWeaponRpf(byte[] rpfBytes)
	{
		List<(string, long)> source;
		try
		{
			source = WeaponRpfMutator.AllEntries(rpfBytes);
		}
		catch (Exception ex)
		{
			return new InstallRefusal("archiveCorrupt", "weapon.rpf", ex.GetType().Name).WithKind(PackageTrust.Gunpack.Kind);
		}
		return PackageTrust.Check(PackageTrust.Gunpack, source.Select(((string Path, long Size) e) => new PackageEntry(e.Path, e.Size)));
	}

	public static InstallRefusal? CheckGunpackWeaponRpf(string rpfPath)
	{
		try
		{
			List<PackageEntry> entries = new List<PackageEntry>();
			using (IArchive archive = RageArchiveWrapper7.OpenRead(rpfPath))
			{
				Walk(archive.Root, "");
			}
			if (entries.Count > 0)
			{
				return PackageTrust.Check(PackageTrust.Gunpack, entries);
			}
			void Walk(IArchiveDirectory d, string prefix)
			{
				IArchiveFile[] files = d.GetFiles();
				foreach (IArchiveFile archiveFile in files)
				{
					entries.Add(new PackageEntry(prefix + archiveFile.Name, archiveFile.Size));
				}
				IArchiveDirectory[] directories = d.GetDirectories();
				foreach (IArchiveDirectory archiveDirectory in directories)
				{
					Walk(archiveDirectory, prefix + archiveDirectory.Name + "/");
				}
			}
		}
		catch (Exception)
		{
		}
		byte[] rpfBytes;
		try
		{
			rpfBytes = File.ReadAllBytes(rpfPath);
		}
		catch (Exception ex2)
		{
			return new InstallRefusal("archiveCorrupt", Path.GetFileName(rpfPath), ex2.GetType().Name).WithKind(PackageTrust.Gunpack.Kind);
		}
		return CheckGunpackWeaponRpf(rpfBytes);
	}

	public static InstallRefusal? CheckZip(string zipPath, PackagePolicy policy, out List<PackageEntry> entries)
	{
		entries = new List<PackageEntry>();
		string fileName = Path.GetFileName(zipPath);
		try
		{
			using ZipArchive zipArchive = ZipFile.OpenRead(zipPath);
			foreach (ZipArchiveEntry entry in zipArchive.Entries)
			{
				if (!entry.FullName.EndsWith('/') && !entry.FullName.EndsWith('\\'))
				{
					if (entry.IsEncrypted)
					{
						return new InstallRefusal("archiveEncrypted", entry.FullName, fileName).WithKind(policy.Kind);
					}
					if (entry.Length > 67108864 && entry.Length > Math.Max(1L, entry.CompressedLength) * 200)
					{
						return new InstallRefusal("archiveBomb", entry.FullName, fileName).WithKind(policy.Kind);
					}
					entries.Add(new PackageEntry(entry.FullName, entry.Length));
				}
			}
		}
		catch (InvalidDataException ex)
		{
			return new InstallRefusal("archiveCorrupt", fileName, ex.GetType().Name).WithKind(policy.Kind);
		}
		return PackageTrust.Check(policy, entries);
	}
}
