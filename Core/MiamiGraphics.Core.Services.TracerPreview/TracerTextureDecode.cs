using System;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.TracerPreview;

public static class TracerTextureDecode
{
	private delegate void BlockFn(byte[] src, int off, byte[] rgba16);

	public static byte[]? Decode(Texture t)
	{
		byte[] array = t.Data?.FullData;
		int width = t.Width;
		int height = t.Height;
		if (array == null || width <= 0 || height <= 0)
		{
			return null;
		}
		int bw = (width + 3) / 4;
		int bh = (height + 3) / 4;
		switch (t.Format)
		{
		case TextureFormat.D3DFMT_DXT1:
			return Blocks(array, width, height, bw, bh, 8, Bc1);
		case TextureFormat.D3DFMT_DXT3:
			return Blocks(array, width, height, bw, bh, 16, Bc2);
		case TextureFormat.D3DFMT_DXT5:
			return Blocks(array, width, height, bw, bh, 16, Bc3);
		case TextureFormat.D3DFMT_ATI1:
			return Blocks(array, width, height, bw, bh, 8, Bc4);
		case TextureFormat.D3DFMT_ATI2:
			return Blocks(array, width, height, bw, bh, 16, Bc5);
		case TextureFormat.D3DFMT_A8:
		{
			if (array.Length < (long)width * (long)height)
			{
				return null;
			}
			byte[] array3 = new byte[checked(width * height * 4)];
			for (int j = 0; j < width * height; j++)
			{
				array3[j * 4 + 3] = array[j];
			}
			return array3;
		}
		case TextureFormat.D3DFMT_X8R8G8B8:
		{
			if (array.Length < (long)width * (long)height * 4)
			{
				return null;
			}
			byte[] array2 = new byte[checked(width * height * 4)];
			Buffer.BlockCopy(array, 0, array2, 0, array2.Length);
			for (int i = 3; i < array2.Length; i += 4)
			{
				array2[i] = byte.MaxValue;
			}
			return array2;
		}
		default:
			return null;
		}
	}

	private static byte[]? Blocks(byte[] data, int w, int h, int bw, int bh, int blockSize, BlockFn fn)
	{
		if (data.Length < (long)bw * (long)bh * blockSize)
		{
			return null;
		}
		byte[] array = new byte[checked(w * h * 4)];
		byte[] array2 = new byte[64];
		for (int i = 0; i < bh; i++)
		{
			for (int j = 0; j < bw; j++)
			{
				Array.Clear(array2);
				fn(data, (i * bw + j) * blockSize, array2);
				for (int k = 0; k < 16; k++)
				{
					int num = j * 4 + (k & 3);
					int num2 = i * 4 + (k >> 2);
					if (num < w && num2 < h)
					{
						int num3 = (num2 * w + num) * 4;
						int num4 = k * 4;
						array[num3] = array2[num4 + 2];
						array[num3 + 1] = array2[num4 + 1];
						array[num3 + 2] = array2[num4];
						array[num3 + 3] = array2[num4 + 3];
					}
				}
			}
		}
		return array;
	}

	private static void Bc1Color(byte[] src, int off, byte[] dst, bool separateAlpha)
	{
		int num = src[off] | (src[off + 1] << 8);
		int num2 = src[off + 2] | (src[off + 3] << 8);
		uint num3 = (uint)(src[off + 4] | (src[off + 5] << 8) | (src[off + 6] << 16) | (src[off + 7] << 24));
		int num4 = (num >> 11) & 0x1F;
		int num5 = (num >> 5) & 0x3F;
		int num6 = num & 0x1F;
		int num7 = (num2 >> 11) & 0x1F;
		int num8 = (num2 >> 5) & 0x3F;
		int num9 = num2 & 0x1F;
		int[] array = new int[16]
		{
			(num4 << 3) | (num4 >> 2),
			(num5 << 2) | (num5 >> 4),
			(num6 << 3) | (num6 >> 2),
			255,
			(num7 << 3) | (num7 >> 2),
			(num8 << 2) | (num8 >> 4),
			(num9 << 3) | (num9 >> 2),
			255,
			0,
			0,
			0,
			0,
			0,
			0,
			0,
			0
		};
		if ((num > num2) | separateAlpha)
		{
			for (int i = 0; i < 3; i++)
			{
				array[8 + i] = (2 * array[i] + array[4 + i]) / 3;
				array[12 + i] = (array[i] + 2 * array[4 + i]) / 3;
			}
			array[11] = 255;
			array[15] = 255;
		}
		else
		{
			for (int j = 0; j < 3; j++)
			{
				array[8 + j] = (array[j] + array[4 + j]) / 2;
			}
			array[11] = 255;
			array[12] = (array[13] = (array[14] = (array[15] = 0)));
		}
		for (int k = 0; k < 16; k++)
		{
			int num10 = (int)(3 & (num3 >> 2 * k));
			for (int l = 0; l < 4; l++)
			{
				dst[k * 4 + l] = (byte)array[num10 * 4 + l];
			}
		}
	}

	private static void Bc3Alpha(byte[] src, int off, byte[] dst, int ch)
	{
		int num = src[off];
		int num2 = src[off + 1];
		int[] array = new int[8] { num, num2, 0, 0, 0, 0, 0, 0 };
		if (num > num2)
		{
			array[2] = (6 * num + num2) / 7;
			array[3] = (5 * num + 2 * num2) / 7;
			array[4] = (4 * num + 3 * num2) / 7;
			array[5] = (3 * num + 4 * num2) / 7;
			array[6] = (2 * num + 5 * num2) / 7;
			array[7] = (num + 6 * num2) / 7;
		}
		else
		{
			array[2] = (4 * num + num2) / 5;
			array[3] = (3 * num + 2 * num2) / 5;
			array[4] = (2 * num + 3 * num2) / 5;
			array[5] = (num + 4 * num2) / 5;
			array[6] = 0;
			array[7] = 255;
		}
		int num3 = src[off + 2] | (src[off + 3] << 8) | (src[off + 4] << 16);
		int num4 = src[off + 5] | (src[off + 6] << 8) | (src[off + 7] << 16);
		for (int i = 0; i < 8; i++)
		{
			dst[i * 4 + ch] = (byte)array[7 & (num3 >> 3 * i)];
		}
		for (int j = 0; j < 8; j++)
		{
			dst[(8 + j) * 4 + ch] = (byte)array[7 & (num4 >> 3 * j)];
		}
	}

	private static void Bc1(byte[] s, int o, byte[] d)
	{
		Bc1Color(s, o, d, separateAlpha: false);
	}

	private static void Bc2(byte[] s, int o, byte[] d)
	{
		Bc1Color(s, o + 8, d, separateAlpha: true);
		for (int i = 0; i < 16; i++)
		{
			int num = i * 4;
			int num2 = 0xF & (s[o + (num >> 3)] >> (num & 7));
			d[i * 4 + 3] = (byte)((num2 << 4) | num2);
		}
	}

	private static void Bc3(byte[] s, int o, byte[] d)
	{
		Bc1Color(s, o + 8, d, separateAlpha: true);
		Bc3Alpha(s, o, d, 3);
	}

	private static void Bc4(byte[] s, int o, byte[] d)
	{
		Bc3Alpha(s, o, d, 0);
		for (int i = 0; i < 16; i++)
		{
			d[i * 4 + 1] = (d[i * 4 + 2] = d[i * 4]);
			d[i * 4 + 3] = byte.MaxValue;
		}
	}

	private static void Bc5(byte[] s, int o, byte[] d)
	{
		Bc3Alpha(s, o, d, 0);
		Bc3Alpha(s, o + 8, d, 1);
		for (int i = 0; i < 16; i++)
		{
			d[i * 4 + 2] = 0;
			d[i * 4 + 3] = byte.MaxValue;
		}
	}
}
