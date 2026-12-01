using System;
using System.Threading.Tasks;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Gunsmith;

internal static class BcBlockEncoder
{
	public static byte[] Encode(byte[] bgra, int w, int h, bool bc3)
	{
		return Encode(bgra, w, h, bc3, null, 0, null);
	}

	public static byte[] Encode(byte[] bgra, int w, int h, bool bc3, byte[]? keep, int keepOffset, bool[]? dirty)
	{
		int bx = Math.Max(1, (w + 3) / 4);
		int num = Math.Max(1, (h + 3) / 4);
		int bb = (bc3 ? 16 : 8);
		byte[] output = new byte[bx * num * bb];
		Parallel.For(0, num, new ParallelOptions
		{
			MaxDegreeOfParallelism = HeavyWork.Workers
		}, (int row) =>
		{
			Span<byte> span = stackalloc byte[64];
			for (int i = 0; i < bx; i++)
			{
				int num2 = (row * bx + i) * bb;
				if (dirty != null && !dirty[row * bx + i])
				{
					keep.AsSpan(keepOffset + num2, bb).CopyTo(output.AsSpan(num2, bb));
				}
				else
				{
					for (int j = 0; j < 4; j++)
					{
						int num3 = Math.Min(h - 1, row * 4 + j);
						for (int k = 0; k < 4; k++)
						{
							int num4 = Math.Min(w - 1, i * 4 + k);
							int num5 = (num3 * w + num4) * 4;
							int num6 = (j * 4 + k) * 4;
							span[num6] = bgra[num5];
							span[num6 + 1] = bgra[num5 + 1];
							span[num6 + 2] = bgra[num5 + 2];
							span[num6 + 3] = bgra[num5 + 3];
						}
					}
					if (bc3)
					{
						EncodeAlpha(span, output.AsSpan(num2, 8));
						EncodeColor(span, output.AsSpan(num2 + 8, 8));
					}
					else
					{
						EncodeColor(span, output.AsSpan(num2, 8));
					}
				}
			}
		});
		return output;
	}

	private static void EncodeAlpha(ReadOnlySpan<byte> block, Span<byte> dst)
	{
		int num = 255;
		int num2 = 0;
		for (int i = 0; i < 16; i++)
		{
			int num3 = block[i * 4 + 3];
			if (num3 < num)
			{
				num = num3;
			}
			if (num3 > num2)
			{
				num2 = num3;
			}
		}
		dst[0] = (byte)num2;
		dst[1] = (byte)num;
		ulong num4 = 0uL;
		if (num2 != num)
		{
			Span<int> span = stackalloc int[8];
			span[0] = num2;
			span[1] = num;
			for (int j = 1; j < 7; j++)
			{
				span[j + 1] = ((7 - j) * num2 + j * num) / 7;
			}
			for (int k = 0; k < 16; k++)
			{
				int num5 = block[k * 4 + 3];
				int num6 = 0;
				int num7 = int.MaxValue;
				for (int l = 0; l < 8; l++)
				{
					int num8 = Math.Abs(span[l] - num5);
					if (num8 < num7)
					{
						num7 = num8;
						num6 = l;
					}
				}
				num4 |= (ulong)((long)num6 << 3 * k);
			}
		}
		for (int m = 0; m < 6; m++)
		{
			dst[2 + m] = (byte)(num4 >> 8 * m);
		}
	}

	private static void EncodeColor(ReadOnlySpan<byte> block, Span<byte> dst)
	{
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		for (int i = 0; i < 16; i++)
		{
			num3 += (double)(int)block[i * 4];
			num2 += (double)(int)block[i * 4 + 1];
			num += (double)(int)block[i * 4 + 2];
		}
		num /= 16.0;
		num2 /= 16.0;
		num3 /= 16.0;
		double num4 = 0.0;
		double num5 = 0.0;
		double num6 = 0.0;
		double num7 = 0.0;
		double num8 = 0.0;
		double num9 = 0.0;
		for (int j = 0; j < 16; j++)
		{
			double num10 = (double)(int)block[j * 4 + 2] - num;
			double num11 = (double)(int)block[j * 4 + 1] - num2;
			double num12 = (double)(int)block[j * 4] - num3;
			num4 += num10 * num10;
			num5 += num11 * num11;
			num6 += num12 * num12;
			num7 += num10 * num11;
			num8 += num10 * num12;
			num9 += num11 * num12;
		}
		double num13 = 1.0;
		double num14 = 1.0;
		double num15 = 1.0;
		for (int k = 0; k < 6; k++)
		{
			double num16 = num4 * num13 + num7 * num14 + num8 * num15;
			double num17 = num7 * num13 + num5 * num14 + num9 * num15;
			double num18 = num8 * num13 + num9 * num14 + num6 * num15;
			double num19 = Math.Sqrt(num16 * num16 + num17 * num17 + num18 * num18);
			if (num19 < 1E-09)
			{
				num13 = (num14 = (num15 = 0.0));
				break;
			}
			num13 = num16 / num19;
			num14 = num17 / num19;
			num15 = num18 / num19;
		}
		double num20 = 0.0;
		double num21 = 0.0;
		for (int l = 0; l < 16; l++)
		{
			double num22 = ((double)(int)block[l * 4 + 2] - num) * num13 + ((double)(int)block[l * 4 + 1] - num2) * num14 + ((double)(int)block[l * 4] - num3) * num15;
			if (num22 < num20)
			{
				num20 = num22;
			}
			if (num22 > num21)
			{
				num21 = num22;
			}
		}
		ushort num23 = To565(num + num13 * num21, num2 + num14 * num21, num3 + num15 * num21);
		ushort num24 = To565(num + num13 * num20, num2 + num14 * num20, num3 + num15 * num20);
		if (num23 < num24)
		{
			ushort num25 = num24;
			num24 = num23;
			num23 = num25;
		}
		uint num26 = 0u;
		if (num23 != num24)
		{
			Span<int> span = stackalloc int[4];
			Span<int> span2 = stackalloc int[4];
			Span<int> span3 = stackalloc int[4];
			From565(num23, out span[0], out span2[0], out span3[0]);
			From565(num24, out span[1], out span2[1], out span3[1]);
			span[2] = (2 * span[0] + span[1]) / 3;
			span2[2] = (2 * span2[0] + span2[1]) / 3;
			span3[2] = (2 * span3[0] + span3[1]) / 3;
			span[3] = (span[0] + 2 * span[1]) / 3;
			span2[3] = (span2[0] + 2 * span2[1]) / 3;
			span3[3] = (span3[0] + 2 * span3[1]) / 3;
			for (int m = 0; m < 16; m++)
			{
				int num27 = block[m * 4];
				int num28 = block[m * 4 + 1];
				int num29 = block[m * 4 + 2];
				int num30 = 0;
				int num31 = int.MaxValue;
				for (int n = 0; n < 4; n++)
				{
					int num32 = span[n] - num29;
					int num33 = span2[n] - num28;
					int num34 = span3[n] - num27;
					int num35 = num32 * num32 * 3 + num33 * num33 * 4 + num34 * num34 * 2;
					if (num35 < num31)
					{
						num31 = num35;
						num30 = n;
					}
				}
				num26 |= (uint)(num30 << 2 * m);
			}
		}
		dst[0] = (byte)num23;
		dst[1] = (byte)(num23 >> 8);
		dst[2] = (byte)num24;
		dst[3] = (byte)(num24 >> 8);
		dst[4] = (byte)num26;
		dst[5] = (byte)(num26 >> 8);
		dst[6] = (byte)(num26 >> 16);
		dst[7] = (byte)(num26 >> 24);
	}

	private static ushort To565(double r, double g, double b)
	{
		int num = (int)Math.Round(Math.Clamp(r, 0.0, 255.0) * 31.0 / 255.0);
		int num2 = (int)Math.Round(Math.Clamp(g, 0.0, 255.0) * 63.0 / 255.0);
		int num3 = (int)Math.Round(Math.Clamp(b, 0.0, 255.0) * 31.0 / 255.0);
		return (ushort)((num << 11) | (num2 << 5) | num3);
	}

	private static void From565(ushort c, out int r, out int g, out int b)
	{
		int num = (c >> 11) & 0x1F;
		int num2 = (c >> 5) & 0x3F;
		int num3 = c & 0x1F;
		r = (num << 3) | (num >> 2);
		g = (num2 << 2) | (num2 >> 4);
		b = (num3 << 3) | (num3 >> 2);
	}
}
