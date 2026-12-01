using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.Billboards;

internal static class BillboardArchiveNav
{
	public static byte[]? Read(IArchiveDirectory root, string[] inner, Dictionary<string, RageArchiveWrapper7>? nested)
	{
		List<RageArchiveWrapper7> list = new List<RageArchiveWrapper7>();
		try
		{
			IArchiveDirectory archiveDirectory = root;
			for (int i = 0; i < inner.Length; i++)
			{
				string seg = inner[i];
				if (i == inner.Length - 1)
				{
					IArchiveFile archiveFile = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(seg, StringComparison.OrdinalIgnoreCase));
					return (archiveFile == null) ? null : Export(archiveFile);
				}
				IArchiveDirectory archiveDirectory2 = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(seg, StringComparison.OrdinalIgnoreCase));
				if (archiveDirectory2 != null)
				{
					archiveDirectory = archiveDirectory2;
					continue;
				}
				if (!seg.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
				{
					return null;
				}
				string key = string.Join('/', inner.Take(i + 1)).ToLowerInvariant();
				RageArchiveWrapper7 rageArchiveWrapper = null;
				if (nested != null && nested.TryGetValue(key, out RageArchiveWrapper7 value))
				{
					rageArchiveWrapper = value;
				}
				else
				{
					IArchiveFile archiveFile2 = archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile x) => x.Name.Equals(seg, StringComparison.OrdinalIgnoreCase));
					if (archiveFile2 == null)
					{
						return null;
					}
					rageArchiveWrapper = InteriorVanillaSource.OpenNested(archiveFile2);
					if (rageArchiveWrapper == null)
					{
						return null;
					}
					if (nested != null)
					{
						nested[key] = rageArchiveWrapper;
					}
					else
					{
						list.Add(rageArchiveWrapper);
					}
				}
				archiveDirectory = rageArchiveWrapper.Root;
			}
			return null;
		}
		finally
		{
			foreach (RageArchiveWrapper7 item in list)
			{
				try
				{
					item.Dispose();
				}
				catch
				{
				}
			}
		}
	}

	public static byte[]? Export(IArchiveFile file)
	{
		if (file is IArchiveResourceFile archiveResourceFile)
		{
			using MemoryStream memoryStream = new MemoryStream();
			archiveResourceFile.Export(memoryStream);
			byte[] array = memoryStream.ToArray();
			if (array.Length < 16 || array[0] != 82 || array[1] != 83 || array[2] != 67 || array[3] != 55)
			{
				throw new InvalidDataException(file.Name + ": ресурс выгрузился без заголовка RSC7.");
			}
			return array;
		}
		return ZalazyService.ReadEntryDecoded(file);
	}
}
