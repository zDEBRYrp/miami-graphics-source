using System;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Vegetation.Formats;

public static class BlockCodec
{
	private const int ParallelRows = 32;

	private static readonly double[] Thirds = BuildThirds();

	private static readonly byte[] Match5 = BuildMatchTable(5);

	private static readonly byte[] Match6 = BuildMatchTable(6);

	private static readonly double[] Weights = new double[4]
	{
		0.0,
		1.0,
		1.0 / 3.0,
		2.0 / 3.0
	};

	private static double[] BuildThirds()
	{
		double[] array = new double[767];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = (double)i / 3.0;
		}
		return array;
	}

	private static byte[] BuildMatchTable(int bits)
	{
		int num = 1 << bits;
		byte[] array = new byte[512];
		for (int i = 0; i < 256; i++)
		{
			int num2 = int.MaxValue;
			for (int j = 0; j < num; j++)
			{
				int num3 = ((bits == 5) ? ((j << 3) | (j >> 2)) : ((j << 2) | (j >> 4)));
				for (int k = 0; k < num; k++)
				{
					int num4 = ((bits == 5) ? ((k << 3) | (k >> 2)) : ((k << 2) | (k >> 4)));
					int num5 = Math.Abs((2 * num3 + num4 + 1) / 3 - i);
					if (num5 < num2)
					{
						num2 = num5;
						array[i * 2] = (byte)j;
						array[i * 2 + 1] = (byte)k;
						if (num5 == 0)
						{
							break;
						}
					}
				}
				if (num2 == 0)
				{
					break;
				}
			}
		}
		return array;
	}

	public static int BlockBytes(TexFormat format)
	{
		if (format != TexFormat.DXT1)
		{
			return 16;
		}
		return 8;
	}

	public static byte[] Encode(TexFormat format, byte[] rgba, int width, int height)
	{
		if (format != TexFormat.DXT1 && format != TexFormat.DXT3 && format != TexFormat.DXT5)
		{
			throw new NotSupportedException($"BlockCodec: формат {format} не блочный DXT.");
		}
		if (rgba.Length < width * height * 4)
		{
			throw new ArgumentException("RGBA короче картинки.", "rgba");
		}
		int bx = Math.Max(1, (width + 3) / 4);
		int num = Math.Max(1, (height + 3) / 4);
		int bb = BlockBytes(format);
		byte[] output = new byte[bx * num * bb];
		if (num >= 32 && (long)bx * (long)num >= 4096)
		{
			BackgroundWork.For(0, num, (int row) =>
			{
				EncodeRow(format, rgba, width, height, row, bx, bb, output);
			});
		}
		else
		{
			for (int num2 = 0; num2 < num; num2++)
			{
				EncodeRow(format, rgba, width, height, num2, bx, bb, output);
			}
		}
		return output;
	}

	private static void EncodeRow(TexFormat format, byte[] rgba, int width, int height, int row, int bx, int bb, byte[] output)
	{
		Span<byte> span = stackalloc byte[64];
		Span<byte> span2 = stackalloc byte[64];
		Span<double> px = stackalloc double[48];
		int num = -1;
		int top = row * 4;
		for (int i = 0; i < bx; i++)
		{
			int left = i * 4;
			ReadBlock(rgba, width, height, left, top, span);
			int num2 = (row * bx + i) * bb;
			if (num >= 0 && span.SequenceEqual(span2))
			{
				Buffer.BlockCopy(output, num, output, num2, bb);
				continue;
			}
			switch (format)
			{
			case TexFormat.DXT5:
				EncodeAlphaBlock(span, output, num2);
				EncodeColourBlock(span, output, num2 + 8, opaque: true, px);
				break;
			case TexFormat.DXT3:
				EncodeSharpAlphaBlock(span, output, num2);
				EncodeColourBlock(span, output, num2 + 8, opaque: true, px);
				break;
			default:
				EncodeColourBlock(span, output, num2, opaque: false, px);
				break;
			}
			span.CopyTo(span2);
			num = num2;
		}
	}

	internal static void ReadBlock(byte[] rgba, int width, int height, int left, int top, Span<byte> block)
	{
		for (int i = 0; i < 4; i++)
		{
			int num = Math.Min(height - 1, top + i);
			for (int j = 0; j < 4; j++)
			{
				int num2 = Math.Min(width - 1, left + j);
				int num3 = (num * width + num2) * 4;
				int num4 = (i * 4 + j) * 4;
				block[num4] = rgba[num3];
				block[num4 + 1] = rgba[num3 + 1];
				block[num4 + 2] = rgba[num3 + 2];
				block[num4 + 3] = rgba[num3 + 3];
			}
		}
	}

	private static int To565(int r, int g, int b)
	{
		return (r >> 3 << 11) | (g >> 2 << 5) | (b >> 3);
	}

	private static int Clamp255(double v)
	{
		if (!(v < 0.0))
		{
			if (!(v > 255.0))
			{
				return (int)v;
			}
			return 255;
		}
		return 0;
	}

	private static int RoundHalfUp(double v)
	{
		return (int)Math.Floor(v + 0.5);
	}

	private static bool MatchPalette(int used, bool opaque, int c0, int c1, double bound, ReadOnlySpan<double> px, out double error, out uint indices)
	{
		int num = (c0 >> 11) & 0x1F;
		int num2 = (c0 >> 5) & 0x3F;
		int num3 = c0 & 0x1F;
		int num4 = (c1 >> 11) & 0x1F;
		int num5 = (c1 >> 5) & 0x3F;
		int num6 = c1 & 0x1F;
		int num7 = (num << 3) | (num >> 2);
		int num8 = (num2 << 2) | (num2 >> 4);
		int num9 = (num3 << 3) | (num3 >> 2);
		int num10 = (num4 << 3) | (num4 >> 2);
		int num11 = (num5 << 2) | (num5 >> 4);
		int num12 = (num6 << 3) | (num6 >> 2);
		bool flag = opaque || c0 > c1;
		double num13 = (flag ? Thirds[2 * num7 + num10 + 1] : ((double)(num7 + num10) / 2.0));
		double num14 = (flag ? Thirds[2 * num8 + num11 + 1] : ((double)(num8 + num11) / 2.0));
		double num15 = (flag ? Thirds[2 * num9 + num12 + 1] : ((double)(num9 + num12) / 2.0));
		double num16 = Thirds[num7 + 2 * num10 + 1];
		double num17 = Thirds[num8 + 2 * num11 + 1];
		double num18 = Thirds[num9 + 2 * num12 + 1];
		error = 0.0;
		indices = 0u;
		for (int i = 0; i < 16; i++)
		{
			if (((used >> i) & 1) == 0)
			{
				indices |= (uint)(3 << (i << 1));
				continue;
			}
			double num19 = px[i * 3];
			double num20 = px[i * 3 + 1];
			double num21 = px[i * 3 + 2];
			double num22 = num19 - (double)num7;
			double num23 = num20 - (double)num8;
			double num24 = num21 - (double)num9;
			double num25 = num22 * num22 * 0.3 + num23 * num23 * 0.59 + num24 * num24 * 0.11;
			num22 = num19 - (double)num10;
			num23 = num20 - (double)num11;
			num24 = num21 - (double)num12;
			double num26 = num22 * num22 * 0.3 + num23 * num23 * 0.59 + num24 * num24 * 0.11;
			num22 = num19 - num13;
			num23 = num20 - num14;
			num24 = num21 - num15;
			double num27 = num22 * num22 * 0.3 + num23 * num23 * 0.59 + num24 * num24 * 0.11;
			int num28 = 0;
			double num29 = num25;
			if (num26 < num29)
			{
				num28 = 1;
				num29 = num26;
			}
			if (num27 < num29)
			{
				num28 = 2;
				num29 = num27;
			}
			if (flag)
			{
				num22 = num19 - num16;
				num23 = num20 - num17;
				num24 = num21 - num18;
				double num30 = num22 * num22 * 0.3 + num23 * num23 * 0.59 + num24 * num24 * 0.11;
				if (num30 < num29)
				{
					num28 = 3;
					num29 = num30;
				}
			}
			error += num29;
			if (error >= bound)
			{
				return false;
			}
			indices |= (uint)(num28 << (i << 1));
		}
		return true;
	}

	private static (int c0, int c1) OrderCodes(int c0, int c1, bool punchThrough)
	{
		int num = c0;
		int num2 = c1;
		if (punchThrough)
		{
			if (num > num2)
			{
				num = c1;
				num2 = c0;
			}
			if (num == num2 && num2 < 65535)
			{
				num2++;
			}
		}
		else if (num <= num2)
		{
			if (num == num2)
			{
				num2 = ((num != 0) ? (num - 1) : 0);
			}
			else
			{
				num = c1;
				num2 = c0;
			}
		}
		return (c0: num, c1: num2);
	}

	private static void EncodeColourBlock(ReadOnlySpan<byte> block, byte[] output, int offset, bool opaque, Span<double> px)
	{
		int num = 0;
		int num2 = 0;
		int num3 = 255;
		int num4 = 255;
		int num5 = 255;
		int num6 = 0;
		int num7 = 0;
		int num8 = 0;
		int num9 = 0;
		int num10 = 0;
		int num11 = 0;
		for (int i = 0; i < 16; i++)
		{
			int num12 = i << 2;
			if (opaque || block[num12 + 3] >= 128)
			{
				num |= 1 << i;
				num2++;
				int num13 = block[num12];
				int num14 = block[num12 + 1];
				int num15 = block[num12 + 2];
				px[i * 3] = num13;
				px[i * 3 + 1] = num14;
				px[i * 3 + 2] = num15;
				if (num13 < num3)
				{
					num3 = num13;
				}
				if (num14 < num4)
				{
					num4 = num14;
				}
				if (num15 < num5)
				{
					num5 = num15;
				}
				if (num13 > num6)
				{
					num6 = num13;
				}
				if (num14 > num7)
				{
					num7 = num14;
				}
				if (num15 > num8)
				{
					num8 = num15;
				}
				num9 += num13;
				num10 += num14;
				num11 += num15;
			}
		}
		if (num2 == 0)
		{
			output[offset] = 0;
			output[offset + 1] = 0;
			output[offset + 2] = 0;
			output[offset + 3] = 0;
			output[offset + 4] = byte.MaxValue;
			output[offset + 5] = byte.MaxValue;
			output[offset + 6] = byte.MaxValue;
			output[offset + 7] = byte.MaxValue;
			return;
		}
		int r = num3;
		int g = num4;
		int b = num5;
		int r2 = num6;
		int g2 = num7;
		int b2 = num8;
		int num16 = num6 - num3;
		int num17 = num7 - num4;
		int num18 = num8 - num5;
		if (num16 * num16 + num17 * num17 + num18 * num18 != 0)
		{
			int num19 = 1073741824;
			int num20 = -1;
			for (int j = 0; j < 16; j++)
			{
				if (((num >> j) & 1) != 0)
				{
					int num21 = j << 2;
					int num22 = block[num21];
					int num23 = block[num21 + 1];
					int num24 = block[num21 + 2];
					int num25 = (num22 - num3) * num16 + (num23 - num4) * num17 + (num24 - num5) * num18;
					if (num25 < num19)
					{
						num19 = num25;
						r = num22;
						g = num23;
						b = num24;
					}
					if (num20 < num25)
					{
						num20 = num25;
						r2 = num22;
						g2 = num23;
						b2 = num24;
					}
				}
			}
		}
		int num26 = To565(r2, g2, b2);
		int num27 = To565(r, g, b);
		MatchPalette(num, opaque, num26, num27, double.PositiveInfinity, px, out var error, out var indices);
		double num28 = 0.0;
		double num29 = 0.0;
		double num30 = 0.0;
		double num31 = 0.0;
		double num32 = 0.0;
		double num33 = 0.0;
		double num34 = 0.0;
		double num35 = 0.0;
		double num36 = 0.0;
		for (int k = 0; k < 16; k++)
		{
			if (((num >> k) & 1) != 0)
			{
				double num37 = Weights[(indices >> (k << 1)) & 3];
				double num38 = 1.0 - num37;
				num28 += num38 * num38;
				num29 += num38 * num37;
				num30 += num37 * num37;
				double num39 = px[k * 3];
				double num40 = px[k * 3 + 1];
				double num41 = px[k * 3 + 2];
				num31 += num38 * num39;
				num34 += num37 * num39;
				num32 += num38 * num40;
				num35 += num37 * num40;
				num33 += num38 * num41;
				num36 += num37 * num41;
			}
		}
		double num42 = num28 * num30 - num29 * num29;
		int c = num26;
		int c2 = num27;
		if (Math.Abs(num42) >= 1E-06)
		{
			c2 = To565(Clamp255((num31 * num30 - num34 * num29) / num42), Clamp255((num32 * num30 - num35 * num29) / num42), Clamp255((num33 * num30 - num36 * num29) / num42));
			c = To565(Clamp255((num34 * num28 - num31 * num29) / num42), Clamp255((num35 * num28 - num32 * num29) / num42), Clamp255((num36 * num28 - num33 * num29) / num42));
		}
		bool punchThrough = !opaque && num2 < 16;
		(int c0, int c1) tuple = OrderCodes(c, c2, punchThrough);
		int num43 = tuple.c0;
		int num44 = tuple.c1;
		double error2 = error;
		uint indices2 = indices;
		if (num43 != num26 || num44 != num27)
		{
			MatchPalette(num, opaque, num43, num44, double.PositiveInfinity, px, out error2, out indices2);
		}
		if (error2 > 0.0)
		{
			int num45 = RoundHalfUp((double)num9 / (double)num2) * 2;
			int num46 = RoundHalfUp((double)num10 / (double)num2) * 2;
			int num47 = RoundHalfUp((double)num11 / (double)num2) * 2;
			var (num48, num49) = OrderCodes((Match5[num45] << 11) | (Match6[num46] << 5) | Match5[num47], (Match5[num45 + 1] << 11) | (Match6[num46 + 1] << 5) | Match5[num47 + 1], punchThrough);
			if ((num48 != num43 || num49 != num44) && MatchPalette(num, opaque, num48, num49, error2, px, out var error3, out var indices3) && error3 < error2)
			{
				num43 = num48;
				num44 = num49;
				indices2 = indices3;
			}
		}
		output[offset] = (byte)(num43 & 0xFF);
		output[offset + 1] = (byte)((num43 >> 8) & 0xFF);
		output[offset + 2] = (byte)(num44 & 0xFF);
		output[offset + 3] = (byte)((num44 >> 8) & 0xFF);
		output[offset + 4] = (byte)(indices2 & 0xFF);
		output[offset + 5] = (byte)((indices2 >> 8) & 0xFF);
		output[offset + 6] = (byte)((indices2 >> 16) & 0xFF);
		output[offset + 7] = (byte)((indices2 >> 24) & 0xFF);
	}

	private static void EncodeAlphaBlock(ReadOnlySpan<byte> block, byte[] output, int offset)
	{
		int num = 255;
		int num2 = 0;
		for (int i = 3; i < 64; i += 4)
		{
			int num3 = block[i];
			if (num3 < num)
			{
				num = num3;
			}
			if (num3 > num2)
			{
				num2 = num3;
			}
		}
		int num4 = num2;
		int num5 = num;
		output[offset] = (byte)num4;
		output[offset + 1] = (byte)num5;
		if (num4 == num5)
		{
			for (int j = 2; j < 8; j++)
			{
				output[offset + j] = 0;
			}
			return;
		}
		Span<double> span = stackalloc double[8];
		span[0] = num4;
		span[1] = num5;
		for (int k = 1; k < 7; k++)
		{
			span[k + 1] = ((double)((7 - k) * num4) + (double)k * (double)num5) / 7.0;
		}
		int num6 = 0;
		int num7 = 0;
		for (int l = 0; l < 16; l++)
		{
			int num8 = block[(l << 2) + 3];
			int num9 = 0;
			if (num8 == num5)
			{
				num9 = 1;
			}
			else if (num8 != num4)
			{
				double num10 = num4 - num8;
				double num11 = num8 - num5;
				if (num11 < num10)
				{
					num10 = num11;
					num9 = 1;
				}
				for (int m = 2; m < 8; m++)
				{
					num11 = Math.Abs(span[m] - (double)num8);
					if (num11 < num10)
					{
						num10 = num11;
						num9 = m;
					}
				}
			}
			if (l < 8)
			{
				num6 |= num9 << l * 3;
			}
			else
			{
				num7 |= num9 << (l - 8) * 3;
			}
		}
		output[offset + 2] = (byte)(num6 & 0xFF);
		output[offset + 3] = (byte)((num6 >> 8) & 0xFF);
		output[offset + 4] = (byte)((num6 >> 16) & 0xFF);
		output[offset + 5] = (byte)(num7 & 0xFF);
		output[offset + 6] = (byte)((num7 >> 8) & 0xFF);
		output[offset + 7] = (byte)((num7 >> 16) & 0xFF);
	}

	private static void EncodeSharpAlphaBlock(ReadOnlySpan<byte> block, byte[] output, int offset)
	{
		for (int i = 0; i < 16; i += 2)
		{
			int num = block[i * 4 + 3] >> 4;
			int num2 = block[(i + 1) * 4 + 3] >> 4;
			output[offset + i / 2] = (byte)(num | (num2 << 4));
		}
	}

	public static byte[] Decode(TexFormat format, ReadOnlySpan<byte> data, int width, int height)
	{
		if (format != TexFormat.DXT1 && format != TexFormat.DXT3 && format != TexFormat.DXT5)
		{
			throw new NotSupportedException($"BlockCodec: формат {format} не блочный DXT.");
		}
		int num = Math.Max(1, (width + 3) / 4);
		int num2 = Math.Max(1, (height + 3) / 4);
		int num3 = BlockBytes(format);
		if (data.Length < num * num2 * num3)
		{
			throw new ArgumentException($"{format} {width}×{height}: нужно {num * num2 * num3} байт, пришло {data.Length}.");
		}
		byte[] array = new byte[width * height * 4];
		Span<byte> colours = stackalloc byte[16];
		Span<byte> alphas = stackalloc byte[8];
		bool flag = format == TexFormat.DXT1;
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				int num4 = (i * num + j) * num3;
				int num5 = (flag ? num4 : (num4 + 8));
				int c = data[num5] | (data[num5 + 1] << 8);
				int c2 = data[num5 + 2] | (data[num5 + 3] << 8);
				FillColours(colours, c, c2, !flag);
				uint num6 = (uint)(data[num5 + 4] | (data[num5 + 5] << 8) | (data[num5 + 6] << 16) | (data[num5 + 7] << 24));
				int num7 = 0;
				int num8 = 0;
				if (format == TexFormat.DXT5)
				{
					FillAlphas(alphas, data[num4], data[num4 + 1]);
					num7 = data[num4 + 2] | (data[num4 + 3] << 8) | (data[num4 + 4] << 16);
					num8 = data[num4 + 5] | (data[num4 + 6] << 8) | (data[num4 + 7] << 16);
				}
				for (int k = 0; k < 16; k++)
				{
					int num9 = j * 4 + (k & 3);
					int num10 = i * 4 + (k >> 2);
					if (num9 < width && num10 < height)
					{
						int num11 = (int)(((num6 >> k * 2) & 3) * 4);
						int num12 = (num10 * width + num9) * 4;
						array[num12] = colours[num11];
						array[num12 + 1] = colours[num11 + 1];
						array[num12 + 2] = colours[num11 + 2];
						switch (format)
						{
						case TexFormat.DXT5:
							array[num12 + 3] = alphas[(((k < 8) ? num7 : num8) >> (k & 7) * 3) & 7];
							break;
						case TexFormat.DXT3:
						{
							int num13 = data[num4 + (k >> 1)];
							array[num12 + 3] = (byte)((((k & 1) == 0) ? (num13 & 0xF) : (num13 >> 4)) * 17);
							break;
						}
						default:
							array[num12 + 3] = colours[num11 + 3];
							break;
						}
					}
				}
			}
		}
		return array;
	}

	private static byte ClampRound(double v)
	{
		if (!(v <= 0.0))
		{
			if (!(v >= 255.0))
			{
				return (byte)Math.Round(v, MidpointRounding.ToEven);
			}
			return byte.MaxValue;
		}
		return 0;
	}

	internal static void FillColours(Span<byte> colours, int c0, int c1, bool opaque)
	{
		int num = (c0 >> 11) & 0x1F;
		int num2 = (c0 >> 5) & 0x3F;
		int num3 = c0 & 0x1F;
		int num4 = (c1 >> 11) & 0x1F;
		int num5 = (c1 >> 5) & 0x3F;
		int num6 = c1 & 0x1F;
		int num7 = (num << 3) | (num >> 2);
		int num8 = (num2 << 2) | (num2 >> 4);
		int num9 = (num3 << 3) | (num3 >> 2);
		int num10 = (num4 << 3) | (num4 >> 2);
		int num11 = (num5 << 2) | (num5 >> 4);
		int num12 = (num6 << 3) | (num6 >> 2);
		colours[0] = (byte)num7;
		colours[1] = (byte)num8;
		colours[2] = (byte)num9;
		colours[3] = byte.MaxValue;
		colours[4] = (byte)num10;
		colours[5] = (byte)num11;
		colours[6] = (byte)num12;
		colours[7] = byte.MaxValue;
		colours[11] = byte.MaxValue;
		if (opaque || c0 > c1)
		{
			colours[8] = ClampRound(Thirds[2 * num7 + num10 + 1]);
			colours[9] = ClampRound(Thirds[2 * num8 + num11 + 1]);
			colours[10] = ClampRound(Thirds[2 * num9 + num12 + 1]);
			colours[12] = ClampRound(Thirds[num7 + 2 * num10 + 1]);
			colours[13] = ClampRound(Thirds[num8 + 2 * num11 + 1]);
			colours[14] = ClampRound(Thirds[num9 + 2 * num12 + 1]);
			colours[15] = byte.MaxValue;
		}
		else
		{
			colours[8] = ClampRound((double)(num7 + num10) / 2.0);
			colours[9] = ClampRound((double)(num8 + num11) / 2.0);
			colours[10] = ClampRound((double)(num9 + num12) / 2.0);
			colours[12] = 0;
			colours[13] = 0;
			colours[14] = 0;
			colours[15] = 0;
		}
	}

	private static void FillAlphas(Span<byte> alphas, int a0, int a1)
	{
		alphas[0] = (byte)a0;
		alphas[1] = (byte)a1;
		if (a0 > a1)
		{
			for (int i = 1; i < 7; i++)
			{
				alphas[i + 1] = ClampRound(((double)((7 - i) * a0) + (double)i * (double)a1) / 7.0);
			}
			return;
		}
		for (int j = 1; j < 5; j++)
		{
			alphas[j + 1] = ClampRound(((double)((5 - j) * a0) + (double)j * (double)a1) / 5.0);
		}
		alphas[6] = 0;
		alphas[7] = byte.MaxValue;
	}
}
