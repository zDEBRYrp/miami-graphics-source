using System;
using System.Collections.Generic;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Billboards;

namespace MiamiGraphics.Core.Services.Roads;

public static class RoadsTextureCodec
{
	public sealed record Level(int Width, int Height, byte[] Rgba);

	public static ResTexFormat? ToResFormat(TextureFormat f)
	{
		return f switch
		{
			TextureFormat.D3DFMT_DXT1 => (ResTexFormat?)ResTexFormat.Dxt1, 
			TextureFormat.D3DFMT_DXT3 => ResTexFormat.Dxt3, 
			TextureFormat.D3DFMT_DXT5 => ResTexFormat.Dxt5, 
			TextureFormat.D3DFMT_A8R8G8B8 => ResTexFormat.A8R8G8B8, 
			TextureFormat.D3DFMT_A8B8G8R8 => ResTexFormat.A8B8G8R8, 
			_ => null, 
		};
	}

	public static int[]? LevelLengths(Texture t)
	{
		ResTexFormat? resTexFormat = ToResFormat(t.Format);
		if (resTexFormat.HasValue)
		{
			ResTexFormat valueOrDefault = resTexFormat.GetValueOrDefault();
			byte[] array = t.Data?.FullData;
			if (array == null)
			{
				return null;
			}
			int num = Math.Max(1, (int)t.Levels);
			int[] array2 = new int[num];
			int num2 = t.Width;
			int num3 = t.Height;
			int num4 = 0;
			for (int i = 0; i < num; i++)
			{
				array2[i] = BlockCodec.LevelBytes(valueOrDefault, num2, num3);
				num4 += array2[i];
				num2 = Math.Max(1, num2 / 2);
				num3 = Math.Max(1, num3 / 2);
			}
			if (num4 != array.Length)
			{
				return null;
			}
			return array2;
		}
		return null;
	}

	public static List<Level> Decode(Texture t)
	{
		ResTexFormat f = ToResFormat(t.Format) ?? throw new NotSupportedException($"{t.Name}: формат {t.Format} не перекодируется");
		int[]? array = LevelLengths(t) ?? throw new NotSupportedException(t.Name + ": уровни не сходятся с данными");
		byte[] fullData = t.Data.FullData;
		List<Level> list = new List<Level>(array.Length);
		int num = t.Width;
		int num2 = t.Height;
		int num3 = 0;
		int[] array2 = array;
		foreach (int num4 in array2)
		{
			byte[] array3 = new byte[num4];
			Buffer.BlockCopy(fullData, num3, array3, 0, num4);
			list.Add(new Level(num, num2, BlockCodec.Decode(f, array3, num, num2)));
			num3 += num4;
			num = Math.Max(1, num / 2);
			num2 = Math.Max(1, num2 / 2);
		}
		return list;
	}

	public static byte[] Encode(Texture t, IReadOnlyList<Level> levels)
	{
		ResTexFormat f = ToResFormat(t.Format) ?? throw new NotSupportedException($"{t.Name}: формат {t.Format} не перекодируется");
		int[] array = LevelLengths(t) ?? throw new NotSupportedException(t.Name + ": уровни не сходятся с данными");
		if (levels.Count != array.Length)
		{
			throw new ArgumentException($"{t.Name}: уровней {levels.Count} вместо {array.Length}");
		}
		byte[] array2 = new byte[t.Data.FullData.Length];
		int num = 0;
		for (int i = 0; i < levels.Count; i++)
		{
			byte[] array3 = BlockCodec.Encode(f, levels[i].Rgba, levels[i].Width, levels[i].Height);
			if (array3.Length != array[i])
			{
				throw new InvalidOperationException($"{t.Name}: уровень {i} {array3.Length} байт вместо {array[i]}");
			}
			Buffer.BlockCopy(array3, 0, array2, num, array3.Length);
			num += array3.Length;
		}
		return array2;
	}
}
