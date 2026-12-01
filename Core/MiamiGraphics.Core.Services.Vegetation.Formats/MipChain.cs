using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Formats;

public static class MipChain
{
	public static int MipSize(int value, int level)
	{
		return Math.Max(1, value >> level);
	}

	public static int FullLevels(int width, int height)
	{
		return (int)Math.Floor(Math.Log2(Math.Max(width, height))) + 1;
	}

	private static byte RoundByte(double v)
	{
		double num = Math.Floor(v + 0.5);
		if (!(num <= 0.0))
		{
			if (!(num >= 255.0))
			{
				return (byte)num;
			}
			return byte.MaxValue;
		}
		return 0;
	}

	public static byte[] Downsample(byte[] rgba, int width, int height)
	{
		int num = Math.Max(1, width >> 1);
		int num2 = Math.Max(1, height >> 1);
		byte[] array = new byte[num * num2 * 4];
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				double num3 = 0.0;
				double num4 = 0.0;
				double num5 = 0.0;
				double num6 = 0.0;
				double num7 = 0.0;
				for (int k = 0; k < 2; k++)
				{
					for (int l = 0; l < 2; l++)
					{
						int num8 = Math.Min(width - 1, j * 2 + l);
						int num9 = (Math.Min(height - 1, i * 2 + k) * width + num8) * 4;
						int num10 = rgba[num9 + 3];
						num3 += (double)(rgba[num9] * num10);
						num4 += (double)(rgba[num9 + 1] * num10);
						num5 += (double)(rgba[num9 + 2] * num10);
						num6 += (double)num10;
						num7 += (double)num10;
					}
				}
				int num11 = (i * num + j) * 4;
				if (num7 > 0.0)
				{
					array[num11] = RoundByte(num3 / num7);
					array[num11 + 1] = RoundByte(num4 / num7);
					array[num11 + 2] = RoundByte(num5 / num7);
				}
				array[num11 + 3] = RoundByte(num6 / 4.0);
			}
		}
		return array;
	}

	public static List<MipLevel> Build(byte[] rgba, int width, int height, int levels)
	{
		if (levels < 1)
		{
			throw new ArgumentOutOfRangeException("levels");
		}
		List<MipLevel> list = new List<MipLevel>(levels)
		{
			new MipLevel(rgba, width, height)
		};
		byte[] rgba2 = rgba;
		int width2 = width;
		int height2 = height;
		for (int i = 1; i < levels; i++)
		{
			rgba2 = Downsample(rgba2, width2, height2);
			width2 = MipSize(width, i);
			height2 = MipSize(height, i);
			list.Add(new MipLevel(rgba2, width2, height2));
		}
		return list;
	}

	public static byte[] Resize(byte[] rgba, int width, int height, int nextWidth, int nextHeight)
	{
		byte[] array = rgba;
		int num = width;
		int num2 = height;
		while (num >= nextWidth * 2 && num2 >= nextHeight * 2)
		{
			array = Downsample(array, num, num2);
			num = Math.Max(1, num >> 1);
			num2 = Math.Max(1, num2 >> 1);
		}
		if (num == nextWidth && num2 == nextHeight)
		{
			if (array != rgba)
			{
				return array;
			}
			return (byte[])rgba.Clone();
		}
		byte[] array2 = new byte[nextWidth * nextHeight * 4];
		for (int i = 0; i < nextHeight; i++)
		{
			double num3 = Math.Max(0.0, Math.Min(num2 - 1, ((double)i + 0.5) * (double)num2 / (double)nextHeight - 0.5));
			int num4 = (int)Math.Floor(num3);
			int num5 = Math.Min(num2 - 1, num4 + 1);
			double num6 = num3 - (double)num4;
			for (int j = 0; j < nextWidth; j++)
			{
				double num7 = Math.Max(0.0, Math.Min(num - 1, ((double)j + 0.5) * (double)num / (double)nextWidth - 0.5));
				int num8 = (int)Math.Floor(num7);
				int num9 = Math.Min(num - 1, num8 + 1);
				double num10 = num7 - (double)num8;
				int num11 = (i * nextWidth + j) * 4;
				for (int k = 0; k < 4; k++)
				{
					double num12 = (double)(int)array[(num4 * num + num8) * 4 + k] * (1.0 - num10) + (double)(int)array[(num4 * num + num9) * 4 + k] * num10;
					double num13 = (double)(int)array[(num5 * num + num8) * 4 + k] * (1.0 - num10) + (double)(int)array[(num5 * num + num9) * 4 + k] * num10;
					array2[num11 + k] = RoundByte(num12 * (1.0 - num6) + num13 * num6);
				}
			}
		}
		return array2;
	}
}
