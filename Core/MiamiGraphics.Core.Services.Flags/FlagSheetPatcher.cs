using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.Flags;

public static class FlagSheetPatcher
{
	public sealed record Found(string Sheet, long Offset, int Length, int Width, int Height, int Levels, TextureFormat Format, byte[] Data);

	public sealed record Unpacked(byte[] Header, byte[] Data, RpfResourceFileEntry Entry);

	internal const uint Rsc7Magic = 927159122u;

	public static Unpacked Unpack(byte[] rsc7)
	{
		if (rsc7 == null || rsc7.Length <= 16 || BitConverter.ToUInt32(rsc7, 0) != 927159122)
		{
			throw new FlagException("bad_input", "не ресурс RSC7");
		}
		byte[] data = (byte[])rsc7.Clone();
		RpfResourceFileEntry rpfResourceFileEntry = RpfFile.CreateResourceFileEntry(ref data, 0u);
		byte[] array;
		try
		{
			array = ResourceBuilder.Decompress(rsc7.AsSpan(16).ToArray());
		}
		catch (Exception ex)
		{
			throw new FlagException("bad_input", "ресурс не распаковывается: " + ex.Message);
		}
		if (array.Length < rpfResourceFileEntry.SystemSize + rpfResourceFileEntry.GraphicsSize)
		{
			throw new FlagException("bad_input", $"распаковано {array.Length} байт, по заголовку {rpfResourceFileEntry.SystemSize + rpfResourceFileEntry.GraphicsSize}");
		}
		return new Unpacked(rsc7.AsSpan(0, 16).ToArray(), array, rpfResourceFileEntry);
	}

	internal static IEnumerable<TextureDictionary> Dictionaries(string fileName, byte[] data, RpfResourceFileEntry entry)
	{
		string text = Path.GetExtension(fileName).ToLowerInvariant();
		entry.Name = Path.GetFileName(fileName);
		List<TextureDictionary> list = new List<TextureDictionary>();
		if (text == ".yft")
		{
			YftFile yftFile = new YftFile();
			yftFile.Load((byte[])data.Clone(), entry);
			FragType fragType = yftFile.Fragment ?? throw new FlagException("bad_input", fileName + ": нет фрагмента");
			Add(fragType.Drawable);
			Add(fragType.DrawableCloth);
			EnvironmentCloth[] array = fragType.Cloths?.data_items ?? Array.Empty<EnvironmentCloth>();
			for (int i = 0; i < array.Length; i++)
			{
				Add(array[i]?.Drawable);
			}
			FragDrawable[] array2 = fragType.DrawableArray?.data_items ?? Array.Empty<FragDrawable>();
			for (int i = 0; i < array2.Length; i++)
			{
				Add(array2[i]);
			}
			FragPhysicsLODGroup physicsLODGroup = fragType.PhysicsLODGroup;
			FragPhysicsLOD[] array3 = new FragPhysicsLOD[3]
			{
				physicsLODGroup?.PhysicsLOD1,
				physicsLODGroup?.PhysicsLOD2,
				physicsLODGroup?.PhysicsLOD3
			};
			for (int i = 0; i < array3.Length; i++)
			{
				FragPhysTypeChild[] array4 = array3[i]?.Children?.data_items ?? Array.Empty<FragPhysTypeChild>();
				foreach (FragPhysTypeChild obj in array4)
				{
					Add(obj?.Drawable1);
					Add(obj?.Drawable2);
				}
			}
		}
		else
		{
			if (!(text == ".ytd"))
			{
				throw new FlagException("bad_input", fileName + ": не yft и не ytd");
			}
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load((byte[])data.Clone(), entry);
			if (ytdFile.TextureDict != null)
			{
				list.Add(ytdFile.TextureDict);
			}
		}
		return list;
		void Add(DrawableBase? d)
		{
			TextureDictionary textureDictionary = d?.ShaderGroup?.TextureDictionary;
			if (textureDictionary != null)
			{
				list.Add(textureDictionary);
			}
		}
	}

	internal static long DataOffset(ulong pointer, int systemSize)
	{
		return (pointer & 0xF0000000u) switch
		{
			1610612736uL => (long)systemSize + (long)(pointer & 0xFFFFFFF), 
			1342177280uL => (long)(pointer & 0xFFFFFFF), 
			_ => -1L, 
		};
	}

	internal static List<Found> Scan(string fileName, byte[] data, RpfResourceFileEntry entry)
	{
		List<Found> list = new List<Found>();
		HashSet<long> hashSet = new HashSet<long>();
		foreach (TextureDictionary item in Dictionaries(fileName, data, entry))
		{
			Texture[] array = item.Textures?.data_items ?? Array.Empty<Texture>();
			foreach (Texture texture in array)
			{
				byte[] array2 = texture?.Data?.FullData;
				if (texture != null && array2 != null && array2.Length != 0 && !string.IsNullOrEmpty(texture.Name))
				{
					long num = DataOffset(texture.DataPointer, entry.SystemSize);
					if (num >= 0 && num + array2.Length <= data.Length && hashSet.Add(num))
					{
						list.Add(new Found(texture.Name.ToLowerInvariant(), num, array2.Length, texture.Width, texture.Height, texture.Levels, texture.Format, array2));
					}
				}
			}
		}
		return list;
	}

	public static List<Found> Scan(string fileName, byte[] rsc7)
	{
		Unpacked unpacked = Unpack(rsc7);
		return Scan(fileName, unpacked.Data, unpacked.Entry);
	}

	public static byte[] Patch(string fileName, byte[] rsc7, IReadOnlyDictionary<string, byte[]> dxtBySheet, FlagPatchReport report)
	{
		if (dxtBySheet == null || dxtBySheet.Count == 0)
		{
			throw new FlagException("bad_input", fileName + ": нечего записывать");
		}
		Unpacked unpacked = Unpack(rsc7);
		Dictionary<string, byte[]> want = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (var (key, value) in dxtBySheet)
		{
			want[key] = value;
		}
		List<Found> source;
		try
		{
			source = Scan(fileName, unpacked.Data, unpacked.Entry);
		}
		catch (FlagException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			throw new FlagException("bad_input", fileName + ": ресурс не читается (" + ex2.Message + ")");
		}
		List<Found> list = (from f in source
			where want.ContainsKey(f.Sheet)
			orderby f.Offset
			select f).ToList();
		foreach (string sheet in want.Keys)
		{
			if (!list.Any((Found h) => h.Sheet.Equals(sheet, StringComparison.OrdinalIgnoreCase)))
			{
				throw new FlagException("sheet_not_found", fileName + ": листа " + sheet + " нет");
			}
		}
		for (int num = 1; num < list.Count; num++)
		{
			if (list[num].Offset < list[num - 1].Offset + list[num - 1].Length)
			{
				throw new FlagException("sheet_mismatch", $"{fileName}: листы {list[num - 1].Sheet} и {list[num].Sheet} перекрываются");
			}
		}
		byte[] array2 = (byte[])unpacked.Data.Clone();
		foreach (Found item in list)
		{
			byte[] array3 = want[item.Sheet];
			if (array3.Length != item.Length)
			{
				throw new FlagException("sheet_mismatch", $"{fileName}: {item.Sheet} {array3.Length} байт, в ресурсе {item.Length}");
			}
			if (item.Format != TextureFormat.D3DFMT_DXT1)
			{
				throw new FlagException("sheet_mismatch", $"{fileName}: {item.Sheet} в формате {item.Format}, ждали DXT1");
			}
			if (!unpacked.Data.AsSpan((int)item.Offset, item.Length).SequenceEqual(item.Data))
			{
				throw new FlagException("sheet_mismatch", $"{fileName}: байты {item.Sheet} по смещению {item.Offset} не совпали с текстурой");
			}
			Buffer.BlockCopy(array3, 0, array2, (int)item.Offset, array3.Length);
			report.Ranges.Add((fileName, item.Sheet, item.Offset, item.Length));
		}
		byte[] array4 = ResourceBuilder.Compress(array2);
		byte[] array5 = new byte[16 + array4.Length];
		Buffer.BlockCopy(unpacked.Header, 0, array5, 0, 16);
		Buffer.BlockCopy(array4, 0, array5, 16, array4.Length);
		Verify(fileName, unpacked.Data, array5, list, want);
		report.Notes.Add($"{fileName}: листов {list.Count}, байт {list.Sum((Found h) => h.Length)}");
		return array5;
	}

	private static void Verify(string fileName, byte[] original, byte[] outRsc, List<Found> hits, Dictionary<string, byte[]> want)
	{
		Unpacked unpacked = Unpack(outRsc);
		if (unpacked.Data.Length != original.Length)
		{
			throw new FlagException("error", $"{fileName}: после записи {unpacked.Data.Length} байт вместо {original.Length}");
		}
		List<(long, long)> list = hits.Select((Found found2) => (Offset: found2.Offset, End: found2.Offset + found2.Length)).ToList();
		for (int num = 0; num < original.Length; num++)
		{
			if (original[num] == unpacked.Data[num])
			{
				continue;
			}
			bool flag = false;
			foreach (var item in list)
			{
				if (num >= item.Item1 && num < item.Item2)
				{
					flag = true;
					break;
				}
			}
			if (!flag)
			{
				throw new FlagException("error", $"{fileName}: отличие вне листа по смещению {num}");
			}
		}
		List<Found> source;
		try
		{
			source = Scan(fileName, unpacked.Data, unpacked.Entry);
		}
		catch (Exception ex)
		{
			throw new FlagException("error", fileName + ": после записи не грузится (" + ex.Message + ")");
		}
		foreach (Found h in hits)
		{
			Found found = source.FirstOrDefault((Found x) => x.Offset == h.Offset);
			if (found == null || !found.Data.AsSpan().SequenceEqual(want[h.Sheet]))
			{
				throw new FlagException("error", fileName + ": " + h.Sheet + " после записи не читается новыми байтами");
			}
		}
	}
}
