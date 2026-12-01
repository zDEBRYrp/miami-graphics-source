using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Flags;

namespace MiamiGraphics.Core.Services.WorldLook;

public static class WorldLookSheets
{
	internal static List<TextureDictionary> Dictionaries(string fileName, byte[] data, RpfResourceFileEntry entry)
	{
		string text = Path.GetExtension(fileName).ToLowerInvariant();
		entry.Name = Path.GetFileName(fileName);
		List<TextureDictionary> list = new List<TextureDictionary>();
		byte[] data2 = (byte[])data.Clone();
		switch (text)
		{
		case ".ytd":
		{
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(data2, entry);
			if (ytdFile.TextureDict != null)
			{
				list.Add(ytdFile.TextureDict);
			}
			break;
		}
		case ".ydr":
		{
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(data2, entry);
			Add(ydrFile.Drawable);
			break;
		}
		case ".ydd":
		{
			YddFile yddFile = new YddFile();
			yddFile.Load(data2, entry);
			Drawable[] array2 = yddFile.Drawables ?? Array.Empty<Drawable>();
			for (int i = 0; i < array2.Length; i++)
			{
				Add(array2[i]);
			}
			break;
		}
		case ".yft":
		{
			YftFile yftFile = new YftFile();
			yftFile.Load(data2, entry);
			FragType fragment = yftFile.Fragment;
			if (fragment != null)
			{
				Add(fragment.Drawable);
				Add(fragment.DrawableCloth);
				FragDrawable[] array = fragment.DrawableArray?.data_items ?? Array.Empty<FragDrawable>();
				for (int i = 0; i < array.Length; i++)
				{
					Add(array[i]);
				}
			}
			break;
		}
		default:
			throw new WorldLookException("unsupported", fileName + ": не ресурс с текстурами");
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

	public static List<WorldSheet> Scan(WorldResource res)
	{
		return Scan(res.Name, res.Data, res.Entry);
	}

	public static List<WorldSheet> Scan(string fileName, byte[] data, RpfResourceFileEntry entry)
	{
		List<WorldSheet> list = new List<WorldSheet>();
		HashSet<long> hashSet = new HashSet<long>();
		foreach (TextureDictionary item in Dictionaries(fileName, data, entry))
		{
			Texture[] array = item.Textures?.data_items ?? Array.Empty<Texture>();
			foreach (Texture texture in array)
			{
				byte[] array2 = texture?.Data?.FullData;
				if (texture != null && array2 != null && array2.Length != 0 && !string.IsNullOrEmpty(texture.Name))
				{
					long num = FlagSheetPatcher.DataOffset(texture.DataPointer, entry.SystemSize);
					if (num >= 0 && num + array2.Length <= data.Length && hashSet.Add(num))
					{
						list.Add(new WorldSheet(texture.Name.ToLowerInvariant(), num, array2.Length, texture.Width, texture.Height, texture.Levels, texture.Format, texture));
					}
				}
			}
		}
		return list;
	}

	public static byte[] Patch(WorldResource res, IReadOnlyDictionary<string, byte[]> bySheet)
	{
		if (bySheet == null || bySheet.Count == 0)
		{
			throw new WorldLookException("bad_input", res.Name + ": нечего записывать");
		}
		List<WorldSheet> source = Scan(res);
		Dictionary<string, byte[]> want = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (var (key, value) in bySheet)
		{
			want[key] = value;
		}
		List<WorldSheet> list = (from f in source
			where want.ContainsKey(f.Name)
			orderby f.Offset
			select f).ToList();
		foreach (string s in want.Keys)
		{
			if (!list.Any((WorldSheet h) => h.Name.Equals(s, StringComparison.OrdinalIgnoreCase)))
			{
				throw new WorldLookException("sheet_not_found", res.Name + ": листа " + s + " нет");
			}
		}
		byte[] array2 = (byte[])res.Data.Clone();
		foreach (WorldSheet item in list)
		{
			byte[] array3 = want[item.Name];
			if (array3.Length != item.Length)
			{
				throw new WorldLookException("sheet_mismatch", $"{res.Name}: {item.Name} {array3.Length} байт, в ресурсе {item.Length}");
			}
			Buffer.BlockCopy(array3, 0, array2, (int)item.Offset, array3.Length);
		}
		byte[] array4 = ResourceBuilder.AddResourceHeader(res.Entry, ResourceBuilder.Compress(array2));
		Verify(res, array4, list, want);
		return array4;
	}

	private static void Verify(WorldResource res, byte[] rsc, List<WorldSheet> hits, Dictionary<string, byte[]> want)
	{
		FlagSheetPatcher.Unpacked unpacked = FlagSheetPatcher.Unpack(rsc);
		if (unpacked.Data.Length != res.Data.Length)
		{
			throw new WorldLookException("error", $"{res.Name}: после записи {unpacked.Data.Length} байт вместо {res.Data.Length}");
		}
		List<(long, long)> list = hits.Select((WorldSheet worldSheet2) => (Offset: worldSheet2.Offset, End: worldSheet2.Offset + worldSheet2.Length)).ToList();
		for (int num = 0; num < res.Data.Length; num++)
		{
			if (res.Data[num] == unpacked.Data[num])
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
				throw new WorldLookException("error", $"{res.Name}: отличие вне листа по смещению {num}");
			}
		}
		List<WorldSheet> source;
		try
		{
			source = Scan(res.Name, unpacked.Data, unpacked.Entry);
		}
		catch (Exception ex)
		{
			throw new WorldLookException("error", res.Name + ": после записи не грузится (" + ex.Message + ")");
		}
		foreach (WorldSheet h in hits)
		{
			WorldSheet worldSheet = source.FirstOrDefault((WorldSheet x) => x.Offset == h.Offset);
			if (worldSheet == null || !worldSheet.Texture.Data.FullData.AsSpan().SequenceEqual(want[h.Name]))
			{
				throw new WorldLookException("error", res.Name + ": " + h.Name + " после записи не читается новыми байтами");
			}
		}
	}
}
