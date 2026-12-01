using System;

namespace MiamiGraphics.Core.Services.Billboards;

public static class BlockCodec
{
	private sealed class Scratch
	{
		public readonly double[] Pixels = new double[48];

		public readonly double[] Distances = new double[4];

		public double MatchError;

		public uint MatchIndices;

		public int OrderedC0;

		public int OrderedC1;
	}

	private static readonly double[] Thirds = BuildThirds();

	private static readonly double[] Weights = new double[4]
	{
		0.0,
		1.0,
		1.0 / 3.0,
		2.0 / 3.0
	};

	private static readonly byte[] Match5 = BuildMatchTable(5);

	private static readonly byte[] Match6 = BuildMatchTable(6);

	public static int BlockBytes(ResTexFormat f)
	{
		return f switch
		{
			ResTexFormat.Dxt1 => 8, 
			ResTexFormat.Dxt3 => 16, 
			ResTexFormat.Dxt5 => 16, 
			_ => 0, 
		};
	}

	public static int LevelBytes(ResTexFormat f, int w, int h)
	{
		int num = BlockBytes(f);
		if (num > 0)
		{
			return Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * num;
		}
		if ((uint)(f - 3) <= 1u)
		{
			return w * h * 4;
		}
		return 0;
	}

	private static double[] BuildThirds()
	{
		double[] array = new double[767];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = (double)i / 3.0;
		}
		return array;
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

	private static byte[] BuildMatchTable(int bits)
	{
		int num = 1 << bits;
		Func<int, int> func = ((bits == 5) ? ((Func<int, int>)((int q) => (q << 3) | (q >> 2))) : ((Func<int, int>)((int q) => (q << 2) | (q >> 4))));
		byte[] array = new byte[512];
		for (int num2 = 0; num2 < 256; num2++)
		{
			double num3 = double.PositiveInfinity;
			for (int num4 = 0; num4 < num; num4++)
			{
				int num5 = func(num4);
				for (int num6 = 0; num6 < num; num6++)
				{
					int num7 = func(num6);
					int num8 = Math.Abs((2 * num5 + num7 + 1) / 3 - num2);
					if ((double)num8 < num3)
					{
						num3 = num8;
						array[num2 * 2] = (byte)num4;
						array[num2 * 2 + 1] = (byte)num6;
						if (num8 == 0)
						{
							break;
						}
					}
				}
				if (num3 == 0.0)
				{
					break;
				}
			}
		}
		return array;
	}

	private static void MatchPalette(Scratch s, int used, bool opaque, int c0, int c1, double bound)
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
		double[] pixels = s.Pixels;
		double[] distances = s.Distances;
		double num19 = 0.0;
		uint num20 = 0u;
		for (int i = 0; i < 16; i++)
		{
			if (((used >> i) & 1) == 0)
			{
				num20 |= (uint)(3 << (i << 1));
				continue;
			}
			int num21 = i * 3;
			double num22 = pixels[num21];
			double num23 = pixels[num21 + 1];
			double num24 = pixels[num21 + 2];
			double num25 = num22 - (double)num7;
			double num26 = num23 - (double)num8;
			double num27 = num24 - (double)num9;
			double num28 = num25 * num25 * 0.3 + num26 * num26 * 0.59 + num27 * num27 * 0.11;
			num25 = num22 - (double)num10;
			num26 = num23 - (double)num11;
			num27 = num24 - (double)num12;
			double num29 = num25 * num25 * 0.3 + num26 * num26 * 0.59 + num27 * num27 * 0.11;
			num25 = num22 - num13;
			num26 = num23 - num14;
			num27 = num24 - num15;
			double num30 = num25 * num25 * 0.3 + num26 * num26 * 0.59 + num27 * num27 * 0.11;
			int num31 = ((num30 < num28 && num30 < num29) ? 2 : ((num29 < num28) ? 1 : 0));
			distances[0] = num28;
			distances[1] = num29;
			distances[2] = num30;
			if (flag)
			{
				num25 = num22 - num16;
				num26 = num23 - num17;
				num27 = num24 - num18;
				double num32 = num25 * num25 * 0.3 + num26 * num26 * 0.59 + num27 * num27 * 0.11;
				if (num32 < num28 && num32 < num29 && num32 < num30)
				{
					num31 = 3;
				}
				distances[3] = num32;
			}
			num19 += distances[num31];
			if (num19 >= bound)
			{
				s.MatchError = num19;
				return;
			}
			num20 |= (uint)(num31 << (i << 1));
		}
		s.MatchError = num19;
		s.MatchIndices = num20;
	}

	private static void OrderCodes(Scratch s, int c0, int c1, bool punchThrough)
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
		s.OrderedC0 = num;
		s.OrderedC1 = num2;
	}

	private static void EncodeColorBlock(Scratch s, byte[] block, byte[] output, int offset, bool opaque)
	{
		double[] pixels = s.Pixels;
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
				pixels[i * 3] = num13;
				pixels[i * 3 + 1] = num14;
				pixels[i * 3 + 2] = num15;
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
		MatchPalette(s, num, opaque, num26, num27, double.PositiveInfinity);
		double matchError = s.MatchError;
		uint matchIndices = s.MatchIndices;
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
				double num37 = Weights[(matchIndices >> (k << 1)) & 3];
				double num38 = 1.0 - num37;
				num28 += num38 * num38;
				num29 += num38 * num37;
				num30 += num37 * num37;
				int num39 = k * 3;
				double num40 = pixels[num39];
				double num41 = pixels[num39 + 1];
				double num42 = pixels[num39 + 2];
				num31 += num38 * num40;
				num34 += num37 * num40;
				num32 += num38 * num41;
				num35 += num37 * num41;
				num33 += num38 * num42;
				num36 += num37 * num42;
			}
		}
		double num43 = num28 * num30 - num29 * num29;
		int c = num26;
		int c2 = num27;
		if (Math.Abs(num43) >= 1E-06)
		{
			c2 = To565(Clamp255((num31 * num30 - num34 * num29) / num43), Clamp255((num32 * num30 - num35 * num29) / num43), Clamp255((num33 * num30 - num36 * num29) / num43));
			c = To565(Clamp255((num34 * num28 - num31 * num29) / num43), Clamp255((num35 * num28 - num32 * num29) / num43), Clamp255((num36 * num28 - num33 * num29) / num43));
		}
		bool punchThrough = !opaque && num2 < 16;
		OrderCodes(s, c, c2, punchThrough);
		int num44 = s.OrderedC0;
		int num45 = s.OrderedC1;
		double num46 = matchError;
		uint num47 = matchIndices;
		if (num44 != num26 || num45 != num27)
		{
			MatchPalette(s, num, opaque, num44, num45, double.PositiveInfinity);
			num46 = s.MatchError;
			num47 = s.MatchIndices;
		}
		if (num46 > 0.0)
		{
			int num48 = (int)Math.Floor((double)num9 / (double)num2 + 0.5) * 2;
			int num49 = (int)Math.Floor((double)num10 / (double)num2 + 0.5) * 2;
			int num50 = (int)Math.Floor((double)num11 / (double)num2 + 0.5) * 2;
			OrderCodes(s, (Match5[num48] << 11) | (Match6[num49] << 5) | Match5[num50], (Match5[num48 + 1] << 11) | (Match6[num49 + 1] << 5) | Match5[num50 + 1], punchThrough);
			int orderedC = s.OrderedC0;
			int orderedC2 = s.OrderedC1;
			if (orderedC != num44 || orderedC2 != num45)
			{
				MatchPalette(s, num, opaque, orderedC, orderedC2, num46);
				if (s.MatchError < num46)
				{
					num44 = orderedC;
					num45 = orderedC2;
					num47 = s.MatchIndices;
				}
			}
		}
		output[offset] = (byte)(num44 & 0xFF);
		output[offset + 1] = (byte)((num44 >> 8) & 0xFF);
		output[offset + 2] = (byte)(num45 & 0xFF);
		output[offset + 3] = (byte)((num45 >> 8) & 0xFF);
		output[offset + 4] = (byte)(num47 & 0xFF);
		output[offset + 5] = (byte)((num47 >> 8) & 0xFF);
		output[offset + 6] = (byte)((num47 >> 16) & 0xFF);
		output[offset + 7] = (byte)((num47 >> 24) & 0xFF);
	}

	private static void EncodeAlphaBlock(byte[] block, byte[] output, int offset)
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
		double num6 = (6.0 * (double)num4 + (double)num5) / 7.0;
		double num7 = (5.0 * (double)num4 + (double)(2 * num5)) / 7.0;
		double num8 = (4.0 * (double)num4 + (double)(3 * num5)) / 7.0;
		double num9 = (3.0 * (double)num4 + (double)(4 * num5)) / 7.0;
		double num10 = (2.0 * (double)num4 + (double)(5 * num5)) / 7.0;
		double num11 = ((double)num4 + 6.0 * (double)num5) / 7.0;
		int num12 = 0;
		int num13 = 0;
		for (int k = 0; k < 16; k++)
		{
			int num14 = block[(k << 2) + 3];
			int num15 = 0;
			if (num14 == num5)
			{
				num15 = 1;
			}
			else if (num14 != num4)
			{
				double num16 = num4 - num14;
				double num17 = num14 - num5;
				if (num17 < num16)
				{
					num16 = num17;
					num15 = 1;
				}
				num17 = Math.Abs(num6 - (double)num14);
				if (num17 < num16)
				{
					num16 = num17;
					num15 = 2;
				}
				num17 = Math.Abs(num7 - (double)num14);
				if (num17 < num16)
				{
					num16 = num17;
					num15 = 3;
				}
				num17 = Math.Abs(num8 - (double)num14);
				if (num17 < num16)
				{
					num16 = num17;
					num15 = 4;
				}
				num17 = Math.Abs(num9 - (double)num14);
				if (num17 < num16)
				{
					num16 = num17;
					num15 = 5;
				}
				num17 = Math.Abs(num10 - (double)num14);
				if (num17 < num16)
				{
					num16 = num17;
					num15 = 6;
				}
				num17 = Math.Abs(num11 - (double)num14);
				if (num17 < num16)
				{
					num15 = 7;
				}
			}
			if (k < 8)
			{
				num12 |= num15 << k * 3;
			}
			else
			{
				num13 |= num15 << (k - 8) * 3;
			}
		}
		output[offset + 2] = (byte)(num12 & 0xFF);
		output[offset + 3] = (byte)((num12 >> 8) & 0xFF);
		output[offset + 4] = (byte)((num12 >> 16) & 0xFF);
		output[offset + 5] = (byte)(num13 & 0xFF);
		output[offset + 6] = (byte)((num13 >> 8) & 0xFF);
		output[offset + 7] = (byte)((num13 >> 16) & 0xFF);
	}

	private static void EncodeSharpAlphaBlock(byte[] block, byte[] output, int offset)
	{
		for (int i = 0; i < 16; i += 2)
		{
			int num = block[i * 4 + 3] >> 4;
			int num2 = block[(i + 1) * 4 + 3] >> 4;
			output[offset + i / 2] = (byte)(num | (num2 << 4));
		}
	}

	private static void EncodeBlock(Scratch s, ResTexFormat f, byte[] block, byte[] output, int offset)
	{
		switch (f)
		{
		case ResTexFormat.Dxt5:
			EncodeAlphaBlock(block, output, offset);
			EncodeColorBlock(s, block, output, offset + 8, opaque: true);
			break;
		case ResTexFormat.Dxt3:
			EncodeSharpAlphaBlock(block, output, offset);
			EncodeColorBlock(s, block, output, offset + 8, opaque: true);
			break;
		default:
			EncodeColorBlock(s, block, output, offset, opaque: false);
			break;
		}
	}

	public static byte[] Encode(ResTexFormat f, byte[] rgba, int width, int height)
	{
		if (width <= 0 || height <= 0)
		{
			throw new ArgumentOutOfRangeException("width");
		}
		if (rgba == null || rgba.Length < width * height * 4)
		{
			throw new ArgumentException($"RGBA {width}×{height}: мало байт ({rgba?.Length ?? 0}).", "rgba");
		}
		if (f == ResTexFormat.A8R8G8B8 || f == ResTexFormat.A8B8G8R8)
		{
			return EncodeArgb(f, rgba, width, height);
		}
		int num = BlockBytes(f);
		if (num == 0)
		{
			throw new NotSupportedException($"Формат {f} кодеком блоков не пишется.");
		}
		int num2 = Math.Max(1, (width + 3) / 4);
		int num3 = Math.Max(1, (height + 3) / 4);
		byte[] array = new byte[num2 * num3 * num];
		Scratch s = new Scratch();
		byte[] array2 = new byte[64];
		byte[] array3 = new byte[64];
		int num4 = -1;
		int num5 = 0;
		for (int i = 0; i < num3; i++)
		{
			int num6 = i * 4;
			int num7 = 0;
			while (num7 < num2)
			{
				int num8 = num7 * 4;
				for (int j = 0; j < 4; j++)
				{
					int num9 = Math.Min(height - 1, num6 + j);
					for (int k = 0; k < 4; k++)
					{
						int num10 = Math.Min(width - 1, num8 + k);
						int num11 = (num9 * width + num10) * 4;
						int num12 = (j * 4 + k) * 4;
						array2[num12] = rgba[num11];
						array2[num12 + 1] = rgba[num11 + 1];
						array2[num12 + 2] = rgba[num11 + 2];
						array2[num12 + 3] = rgba[num11 + 3];
					}
				}
				if (num4 >= 0 && array2.AsSpan().SequenceEqual(array3))
				{
					Buffer.BlockCopy(array, num4, array, num5, num);
				}
				else
				{
					EncodeBlock(s, f, array2, array, num5);
					Buffer.BlockCopy(array2, 0, array3, 0, 64);
					num4 = num5;
				}
				num7++;
				num5 += num;
			}
		}
		return array;
	}

	private static byte[] EncodeArgb(ResTexFormat f, byte[] rgba, int width, int height)
	{
		int num = width * height * 4;
		byte[] array = new byte[num];
		if (f == ResTexFormat.A8B8G8R8)
		{
			Buffer.BlockCopy(rgba, 0, array, 0, num);
			return array;
		}
		for (int i = 0; i < num; i += 4)
		{
			array[i] = rgba[i + 2];
			array[i + 1] = rgba[i + 1];
			array[i + 2] = rgba[i];
			array[i + 3] = rgba[i + 3];
		}
		return array;
	}

	private static byte ClampedByte(double v)
	{
		if (!(v > 0.0))
		{
			return 0;
		}
		if (v >= 255.0)
		{
			return byte.MaxValue;
		}
		return (byte)Math.Round(v, MidpointRounding.ToEven);
	}

	public static byte[] Decode(ResTexFormat f, byte[] data, int width, int height)
	{
		if (width <= 0 || height <= 0)
		{
			throw new ArgumentOutOfRangeException("width");
		}
		if (f == ResTexFormat.A8R8G8B8 || f == ResTexFormat.A8B8G8R8)
		{
			int num = width * height * 4;
			if (data.Length < num)
			{
				throw new ArgumentException($"{f} {width}×{height}: мало байт ({data.Length} из {num}).");
			}
			byte[] array = new byte[num];
			if (f == ResTexFormat.A8B8G8R8)
			{
				Buffer.BlockCopy(data, 0, array, 0, num);
				return array;
			}
			for (int i = 0; i < num; i += 4)
			{
				array[i] = data[i + 2];
				array[i + 1] = data[i + 1];
				array[i + 2] = data[i];
				array[i + 3] = data[i + 3];
			}
			return array;
		}
		int num2 = BlockBytes(f);
		if (num2 == 0)
		{
			throw new NotSupportedException($"Формат {f} кодеком блоков не читается.");
		}
		int num3 = Math.Max(1, (width + 3) / 4);
		int num4 = Math.Max(1, (height + 3) / 4);
		if (data.Length < num3 * num4 * num2)
		{
			throw new ArgumentException($"{f} {width}×{height}: блоки оборваны ({data.Length} из {num3 * num4 * num2} байт).");
		}
		byte[] array2 = new byte[width * height * 4];
		bool flag = f == ResTexFormat.Dxt1;
		byte[] array3 = new byte[16];
		byte[] array4 = new byte[8];
		int num5 = 0;
		for (int j = 0; j < num4; j++)
		{
			int num6 = 0;
			while (num6 < num3)
			{
				int num7 = (flag ? num5 : (num5 + 8));
				int c = data[num7] | (data[num7 + 1] << 8);
				int c2 = data[num7 + 2] | (data[num7 + 3] << 8);
				FillColors(array3, c, c2, !flag);
				uint num8 = (uint)(data[num7 + 4] | (data[num7 + 5] << 8) | (data[num7 + 6] << 16) | (data[num7 + 7] << 24));
				int num9 = 0;
				int num10 = 0;
				if (f == ResTexFormat.Dxt5)
				{
					FillAlphas(array4, data[num5], data[num5 + 1]);
					num9 = data[num5 + 2] | (data[num5 + 3] << 8) | (data[num5 + 4] << 16);
					num10 = data[num5 + 5] | (data[num5 + 6] << 8) | (data[num5 + 7] << 16);
				}
				int num11 = num6 * 4;
				int num12 = j * 4;
				for (int k = 0; k < 16; k++)
				{
					int num13 = num11 + (k & 3);
					int num14 = num12 + (k >> 2);
					if (num13 < width && num14 < height)
					{
						int num15 = (int)(((num8 >> k * 2) & 3) * 4);
						int num16 = (num14 * width + num13) * 4;
						array2[num16] = array3[num15];
						array2[num16 + 1] = array3[num15 + 1];
						array2[num16 + 2] = array3[num15 + 2];
						switch (f)
						{
						case ResTexFormat.Dxt5:
							array2[num16 + 3] = array4[(((k < 8) ? num9 : num10) >> (k & 7) * 3) & 7];
							break;
						case ResTexFormat.Dxt3:
						{
							int num17 = data[num5 + (k >> 1)];
							array2[num16 + 3] = (byte)((((k & 1) == 0) ? (num17 & 0xF) : (num17 >> 4)) * 17);
							break;
						}
						default:
							array2[num16 + 3] = array3[num15 + 3];
							break;
						}
					}
				}
				num6++;
				num5 += num2;
			}
		}
		return array2;
	}

	private static void FillColors(byte[] colors, int c0, int c1, bool opaque)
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
		colors[0] = (byte)num7;
		colors[1] = (byte)num8;
		colors[2] = (byte)num9;
		colors[3] = byte.MaxValue;
		colors[4] = (byte)num10;
		colors[5] = (byte)num11;
		colors[6] = (byte)num12;
		colors[7] = byte.MaxValue;
		colors[11] = byte.MaxValue;
		if (opaque || c0 > c1)
		{
			colors[8] = ClampedByte(Thirds[2 * num7 + num10 + 1]);
			colors[9] = ClampedByte(Thirds[2 * num8 + num11 + 1]);
			colors[10] = ClampedByte(Thirds[2 * num9 + num12 + 1]);
			colors[12] = ClampedByte(Thirds[num7 + 2 * num10 + 1]);
			colors[13] = ClampedByte(Thirds[num8 + 2 * num11 + 1]);
			colors[14] = ClampedByte(Thirds[num9 + 2 * num12 + 1]);
			colors[15] = byte.MaxValue;
		}
		else
		{
			colors[8] = ClampedByte((double)(num7 + num10) / 2.0);
			colors[9] = ClampedByte((double)(num8 + num11) / 2.0);
			colors[10] = ClampedByte((double)(num9 + num12) / 2.0);
			colors[12] = 0;
			colors[13] = 0;
			colors[14] = 0;
			colors[15] = 0;
		}
	}

	private static void FillAlphas(byte[] alphas, int a0, int a1)
	{
		alphas[0] = (byte)a0;
		alphas[1] = (byte)a1;
		if (a0 > a1)
		{
			for (int i = 1; i < 7; i++)
			{
				alphas[i + 1] = ClampedByte((double)((7 - i) * a0 + i * a1) / 7.0);
			}
			return;
		}
		for (int j = 1; j < 5; j++)
		{
			alphas[j + 1] = ClampedByte((double)((5 - j) * a0 + j * a1) / 5.0);
		}
		alphas[6] = 0;
		alphas[7] = byte.MaxValue;
	}
}
