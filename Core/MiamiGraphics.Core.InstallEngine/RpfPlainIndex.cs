using System.Collections.Generic;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.InstallEngine;

public sealed class RpfPlainIndex : IArchiveIndex
{
	private readonly SetArchiveIndex _inner;

	private RpfPlainIndex(IEnumerable<string> paths)
	{
		_inner = new SetArchiveIndex(paths);
	}

	public static RpfPlainIndex Read(string rpfPath)
	{
		List<string> list = new List<string>();
		using (IArchive archive = RageArchiveWrapper7.OpenRead(rpfPath))
		{
			Walk(archive.Root, "");
			return new RpfPlainIndex(list);
		}
		void Walk(IArchiveDirectory dir, string prefix)
		{
			IArchiveFile[] files = dir.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				list.Add(prefix + archiveFile.Name);
			}
			IArchiveDirectory[] directories = dir.GetDirectories();
			foreach (IArchiveDirectory archiveDirectory in directories)
			{
				list.Add(prefix + archiveDirectory.Name);
				Walk(archiveDirectory, prefix + archiveDirectory.Name + "/");
			}
		}
	}

	public bool? Contains(string normalizedPath)
	{
		return _inner.Contains(normalizedPath);
	}
}
