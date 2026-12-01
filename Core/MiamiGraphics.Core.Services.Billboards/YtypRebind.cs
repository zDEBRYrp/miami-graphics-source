using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.Billboards;

public static class YtypRebind
{
	private const uint Rsc7Magic = 927159122u;

	public static byte[] Rebind(byte[] ytypRsc7, IReadOnlyList<(uint Arch, uint OldTxd, uint NewTxd)> items, out IReadOnlyList<uint> notFound)
	{
		if (ytypRsc7 == null || ytypRsc7.Length <= 16 || BinaryPrimitives.ReadUInt32LittleEndian(ytypRsc7) != 927159122)
		{
			throw new InvalidDataException("ytyp: не ресурс RSC7.");
		}
		byte[] array = ytypRsc7.AsSpan(0, 16).ToArray();
		byte[] array2;
		try
		{
			array2 = ResourceEditor.Inflate(ytypRsc7, 16);
		}
		catch (Exception ex)
		{
			throw new InvalidDataException("ytyp: данные не разжимаются (" + ex.Message + ").", ex);
		}
		List<uint> list = new List<uint>();
		List<(uint, uint)> list2 = new List<(uint, uint)>();
		foreach (var item4 in items ?? Array.Empty<(uint, uint, uint)>())
		{
			uint item = item4.Arch;
			uint item2 = item4.OldTxd;
			uint item3 = item4.NewTxd;
			int num = 0;
			for (int i = 0; i + 8 <= array2.Length; i += 4)
			{
				if (BinaryPrimitives.ReadUInt32LittleEndian(array2.AsSpan(i, 4)) == item)
				{
					uint num2 = BinaryPrimitives.ReadUInt32LittleEndian(array2.AsSpan(i + 4, 4));
					if (num2 == item2)
					{
						BinaryPrimitives.WriteUInt32LittleEndian(array2.AsSpan(i + 4, 4), item3);
						num++;
					}
					else if (num2 == item3)
					{
						num++;
					}
				}
			}
			if (num == 0)
			{
				list.Add(item);
			}
			else
			{
				list2.Add((item, item3));
			}
		}
		notFound = list;
		if (list2.Count == 0)
		{
			return ytypRsc7;
		}
		byte[] data = array.ToArray();
		RpfResourceFileEntry rpfResourceFileEntry = RpfFile.CreateResourceFileEntry(ref data, 0u);
		rpfResourceFileEntry.Name = "billboards.ytyp";
		rpfResourceFileEntry.NameLower = rpfResourceFileEntry.Name;
		YtypFile ytypFile = new YtypFile();
		try
		{
			ytypFile.Load(array2, rpfResourceFileEntry);
		}
		catch (Exception ex2)
		{
			throw new InvalidDataException("ytyp после правки не читается (" + ex2.Message + ").", ex2);
		}
		Archetype[] source = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
		foreach (var item5 in list2)
		{
			var (arch, newTxd) = item5;
			if (!source.Any((Archetype a) => a != null && a._BaseArchetypeDef.name.Hash == arch && a._BaseArchetypeDef.textureDictionary.Hash == newTxd))
			{
				throw new InvalidDataException($"ytyp: архетип 0x{arch:X8} не перепривязан на 0x{newTxd:X8} (сверка CodeWalker).");
			}
		}
		return ResourceEditor.Deflate(array, array2);
	}
}
