using System;

namespace MiamiGraphics.Core.Services.Billboards;

public static class TexturePayload
{
	public static byte[] Build(ResTexture t, byte[] newLevel0Rgba, byte[]? originalLevel0Rgba, byte[]? originalPayload)
	{
		if (t == null)
		{
			throw new ArgumentNullException("t");
		}
		if (t.Format == ResTexFormat.Other || t.LevelBytes.Length != t.Levels)
		{
			throw new NotSupportedException($"Текстура {t.Name} формата 0x{t.RawFormat:X} этой правкой не пишется.");
		}
		int width = t.Width;
		int height = t.Height;
		if (newLevel0Rgba == null || newLevel0Rgba.Length != width * height * 4)
		{
			throw new ArgumentException($"Текстура {t.Name}: новый уровень {newLevel0Rgba?.Length ?? 0} байт вместо {width * height * 4}.", "newLevel0Rgba");
		}
		int num = BlockCodec.BlockBytes(t.Format);
		bool flag = num > 0 && originalLevel0Rgba != null && originalLevel0Rgba.Length == newLevel0Rgba.Length && originalPayload != null && originalPayload.Length == t.Bytes;
		byte[] array = (flag ? ((byte[])originalPayload.Clone()) : new byte[t.Bytes]);
		byte[] mask = (flag ? ChangedMask(newLevel0Rgba, originalLevel0Rgba, width * height) : null);
		byte[] rgba = newLevel0Rgba;
		int num2 = width;
		int num3 = height;
		int num4 = 0;
		for (int i = 0; i < t.Levels; i++)
		{
			int num5 = BlockCodec.LevelBytes(t.Format, num2, num3);
			if (num5 != t.LevelBytes[i] || num4 + num5 > array.Length)
			{
				throw new InvalidOperationException("Текстура " + t.Name + ": уровни длиннее самой текстуры.");
			}
			if (flag)
			{
				PatchTouchedBlocks(t.Format, num, rgba, mask, num2, num3, array, num4);
			}
			else
			{
				Buffer.BlockCopy(BlockCodec.Encode(t.Format, rgba, num2, num3), 0, array, num4, num5);
			}
			num4 += num5;
			if (i + 1 < t.Levels)
			{
				if (flag)
				{
					mask = HalveMask(mask, num2, num3);
				}
				(rgba, num2, num3) = Halve(rgba, num2, num3);
				if (flag && !Any(mask))
				{
					num4 = SumRest(t, i + 1, num4);
					break;
				}
			}
		}
		if (num4 != array.Length)
		{
			throw new InvalidOperationException($"Текстура {t.Name}: уровни не сошлись с длиной ({num4} из {array.Length}).");
		}
		return array;
	}

	private static int SumRest(ResTexture t, int from, int offset)
	{
		for (int i = from; i < t.Levels; i++)
		{
			offset += t.LevelBytes[i];
		}
		return offset;
	}

	private static bool Any(byte[] mask)
	{
		for (int i = 0; i < mask.Length; i++)
		{
			if (mask[i] != 0)
			{
				return true;
			}
		}
		return false;
	}

	private static void PatchTouchedBlocks(ResTexFormat f, int blockBytes, byte[] rgba, byte[] mask, int w, int h, byte[] output, int levelOffset)
	{
		int num = Math.Max(1, (w + 3) / 4);
		int num2 = Math.Max(1, (h + 3) / 4);
		bool[] array = new bool[num * num2];
		int num3 = int.MaxValue;
		int num4 = int.MaxValue;
		int num5 = -1;
		int num6 = -1;
		for (int i = 0; i < h; i++)
		{
			int num7 = i * w;
			int num8 = i >> 2;
			for (int j = 0; j < w; j++)
			{
				if (mask[num7 + j] != 0)
				{
					int num9 = j >> 2;
					array[num8 * num + num9] = true;
					if (num9 < num3)
					{
						num3 = num9;
					}
					if (num9 > num5)
					{
						num5 = num9;
					}
					if (num8 < num4)
					{
						num4 = num8;
					}
					if (num8 > num6)
					{
						num6 = num8;
					}
				}
			}
		}
		if (num5 < 0)
		{
			return;
		}
		int num10 = num3 * 4;
		int num11 = num4 * 4;
		int num12 = Math.Min(w, (num5 + 1) * 4);
		int num13 = Math.Min(h, (num6 + 1) * 4);
		int num14 = num12 - num10;
		int num15 = num13 - num11;
		byte[] array2 = new byte[num14 * num15 * 4];
		for (int k = 0; k < num15; k++)
		{
			Buffer.BlockCopy(rgba, ((num11 + k) * w + num10) * 4, array2, k * num14 * 4, num14 * 4);
		}
		byte[] src = BlockCodec.Encode(f, array2, num14, num15);
		int num16 = Math.Max(1, (num14 + 3) / 4);
		for (int l = num4; l <= num6; l++)
		{
			for (int m = num3; m <= num5; m++)
			{
				if (array[l * num + m])
				{
					int srcOffset = ((l - num4) * num16 + (m - num3)) * blockBytes;
					int dstOffset = levelOffset + (l * num + m) * blockBytes;
					Buffer.BlockCopy(src, srcOffset, output, dstOffset, blockBytes);
				}
			}
		}
	}

	private static byte[] ChangedMask(byte[] rgba, byte[] original, int count)
	{
		byte[] array = new byte[count];
		int num = 0;
		int num2 = 0;
		while (num < count)
		{
			if (rgba[num2] != original[num2] || rgba[num2 + 1] != original[num2 + 1] || rgba[num2 + 2] != original[num2 + 2] || rgba[num2 + 3] != original[num2 + 3])
			{
				array[num] = 1;
			}
			num++;
			num2 += 4;
		}
		return array;
	}

	internal static byte[] HalveMask(byte[] mask, int width, int height)
	{
		int num = Math.Max(1, width >> 1);
		int num2 = Math.Max(1, height >> 1);
		byte[] array = new byte[num * num2];
		for (int i = 0; i < num2; i++)
		{
			int num3 = Math.Min(height - 1, i * 2) * width;
			int num4 = Math.Min(height - 1, i * 2 + 1) * width;
			for (int j = 0; j < num; j++)
			{
				int num5 = Math.Min(width - 1, j * 2);
				int num6 = Math.Min(width - 1, j * 2 + 1);
				array[i * num + j] = (byte)(mask[num3 + num5] | mask[num3 + num6] | mask[num4 + num5] | mask[num4 + num6]);
			}
		}
		return array;
	}

	internal static (byte[] Rgba, int Width, int Height) Halve(byte[] rgba, int width, int height)
	{
		int num = Math.Max(1, width >> 1);
		int num2 = Math.Max(1, height >> 1);
		byte[] array = new byte[num * num2 * 4];
		for (int i = 0; i < num2; i++)
		{
			int num3 = Math.Min(height - 1, i * 2) * width;
			int num4 = Math.Min(height - 1, i * 2 + 1) * width;
			for (int j = 0; j < num; j++)
			{
				int num5 = Math.Min(width - 1, j * 2);
				int num6 = Math.Min(width - 1, j * 2 + 1);
				int num7 = (num3 + num5) * 4;
				int num8 = (num3 + num6) * 4;
				int num9 = (num4 + num5) * 4;
				int num10 = (num4 + num6) * 4;
				int num11 = (i * num + j) * 4;
				for (int k = 0; k < 4; k++)
				{
					array[num11 + k] = (byte)(rgba[num7 + k] + rgba[num8 + k] + rgba[num9 + k] + rgba[num10 + k] + 2 >> 2);
				}
			}
		}
		return (Rgba: array, Width: num, Height: num2);
	}
}
