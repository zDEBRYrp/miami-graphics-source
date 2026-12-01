using System;
using System.Collections.Generic;
using System.Linq;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using SharpDX;

namespace MiamiGraphics.Core.Services.Mapping;

public static class LampGlass
{
	private static readonly uint EmissiveHash = JenkHash.GenHash("emissivemultiplier");

	private static readonly uint DiffuseHash = JenkHash.GenHash("diffusesampler");

	public static int Tint(DrawableBase? drawable, (byte r, byte g, byte b) color)
	{
		ShaderFX[] array = drawable?.ShaderGroup?.Shaders?.data_items;
		Texture[] array2 = drawable?.ShaderGroup?.TextureDictionary?.Textures?.data_items;
		if (array == null || array2 == null || array2.Length == 0)
		{
			return 0;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		ShaderFX[] array3 = array;
		foreach (ShaderFX obj in array3)
		{
			ShaderParameter[] array4 = obj.ParametersList?.Parameters;
			MetaName[] array5 = obj.ParametersList?.Hashes;
			if (array4 == null || array5 == null)
			{
				continue;
			}
			bool flag = false;
			List<string> list = new List<string>();
			for (int j = 0; j < array4.Length && j < array5.Length; j++)
			{
				if (array5[j] == (MetaName)EmissiveHash && array4[j].Data is Vector4 { X: >0f })
				{
					flag = true;
				}
				if (array4[j].Data is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name))
				{
					if (array5[j] == (MetaName)DiffuseHash)
					{
						list.Add(textureBase.Name);
					}
					else
					{
						hashSet2.Add(textureBase.Name);
					}
				}
			}
			foreach (string item in list)
			{
				(flag ? hashSet : hashSet2).Add(item);
			}
		}
		int num = 0;
		Texture[] array6 = array2;
		foreach (Texture texture in array6)
		{
			if (texture != null && hashSet.Contains(texture.Name) && !hashSet2.Contains(texture.Name) && TintTexture(texture, color))
			{
				num++;
			}
		}
		return num;
	}

	private static bool TintTexture(Texture tex, (byte r, byte g, byte b) color)
	{
		byte[] pixels;
		try
		{
			pixels = DDSIO.GetPixels(tex, 0);
		}
		catch
		{
			return false;
		}
		int width = tex.Width;
		int height = tex.Height;
		if (pixels == null || width <= 0 || height <= 0 || pixels.Length < (long)width * (long)height * 4)
		{
			return false;
		}
		double num = (int)Math.Max(color.r, Math.Max(color.g, color.b));
		double num2 = ((num > 0.0) ? ((double)(int)color.r / num) : 0.0);
		double num3 = ((num > 0.0) ? ((double)(int)color.g / num) : 0.0);
		double num4 = ((num > 0.0) ? ((double)(int)color.b / num) : 0.0);
		double num5 = ((num / 255.0 < 0.2) ? (num / 255.0) : 1.0);
		byte[] array = new byte[width * height * 4];
		for (int i = 0; i < width * height; i++)
		{
			int num6 = i * 4;
			double num7 = (double)(int)Math.Max(pixels[num6], Math.Max(pixels[num6 + 1], pixels[num6 + 2])) * num5;
			array[num6] = (byte)Math.Clamp(Math.Round(num7 * num4), 0.0, 255.0);
			array[num6 + 1] = (byte)Math.Clamp(Math.Round(num7 * num3), 0.0, 255.0);
			array[num6 + 2] = (byte)Math.Clamp(Math.Round(num7 * num2), 0.0, 255.0);
			array[num6 + 3] = pixels[num6 + 3];
		}
		List<byte[]> list = new List<byte[]> { array };
		int num8 = width;
		int num9 = height;
		while (num8 > 1 || num9 > 1)
		{
			var (item, num10, num11) = Half(list[list.Count - 1], num8, num9);
			list.Add(item);
			num8 = num10;
			num9 = num11;
		}
		tex.Format = TextureFormat.D3DFMT_A8R8G8B8;
		tex.Levels = (byte)list.Count;
		tex.Stride = (ushort)(width * 4);
		tex.Data = new TextureData
		{
			FullData = list.SelectMany((byte[] x) => x).ToArray()
		};
		return true;
	}

	private static (byte[] Data, int W, int H) Half(byte[] src, int w, int h)
	{
		int num = Math.Max(1, w / 2);
		int num2 = Math.Max(1, h / 2);
		byte[] array = new byte[num * num2 * 4];
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				for (int k = 0; k < 4; k++)
				{
					int num3 = Math.Min(j * 2, w - 1);
					int num4 = Math.Min(i * 2, h - 1);
					int num5 = Math.Min(num3 + 1, w - 1);
					int num6 = Math.Min(num4 + 1, h - 1);
					int num7 = src[(num4 * w + num3) * 4 + k] + src[(num4 * w + num5) * 4 + k] + src[(num6 * w + num3) * 4 + k] + src[(num6 * w + num5) * 4 + k];
					array[(i * num + j) * 4 + k] = (byte)((num7 + 2) / 4);
				}
			}
		}
		return (Data: array, W: num, H: num2);
	}
}
