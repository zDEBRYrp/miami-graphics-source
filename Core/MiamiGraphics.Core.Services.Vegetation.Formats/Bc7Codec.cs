using System;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.Vegetation.Formats;

public static class Bc7Codec
{
	private readonly record struct Mode(int Ns, int Pb, int Rb, int Isb, int Cb, int Ab, int Epb, int Spb, int Ib, int Ib2);

	private ref struct Bits(ReadOnlySpan<byte> b)
	{
		private readonly ReadOnlySpan<byte> _b = b;

		private int _pos = 0;

		public int Read(int count)
		{
			int num = 0;
			int num2 = 0;
			while (num2 < count)
			{
				num |= ((_b[_pos >> 3] >> (_pos & 7)) & 1) << num2;
				num2++;
				_pos++;
			}
			return num;
		}
	}

	private static readonly ushort[] Partition2 = new ushort[64]
	{
		52428, 34952, 61166, 60616, 51328, 65260, 65224, 60544, 51200, 65516,
		65152, 59392, 65512, 65280, 65520, 61440, 63248, 142, 28928, 2254,
		140, 29456, 12544, 36046, 2188, 12560, 26214, 13932, 6120, 4080,
		29070, 14748, 43690, 61680, 23130, 13260, 15420, 21930, 38550, 42330,
		29646, 5064, 12876, 15324, 27030, 49980, 39270, 1632, 626, 1252,
		20032, 10016, 51510, 37740, 14790, 25500, 37686, 40134, 33150, 59160,
		52464, 4044, 30532, 60962
	};

	private static readonly uint[] Partition3 = new uint[64]
	{
		2858963024u, 1784303680u, 1515864576u, 1414570152u, 2779054080u, 2694860880u, 1431675040u, 1515868240u, 2857697280u, 2857719040u,
		2863289600u, 2425393296u, 2492765332u, 2762253476u, 2846200912u, 705315408u, 2777960512u, 172118100u, 2779096320u, 1436590240u,
		2829603924u, 1785348160u, 2762231808u, 437912832u, 5285028u, 2862977168u, 342452500u, 1768494080u, 2693105056u, 2860651540u,
		1352967248u, 1784283648u, 2846195712u, 1351655592u, 2829094992u, 606348324u, 11162880u, 613566756u, 608801316u, 1352993360u,
		1342874960u, 2863285316u, 1717960704u, 2778768800u, 1352683680u, 1764256040u, 1152035396u, 1717986816u, 2856600644u, 1420317864u,
		2508232064u, 2526451200u, 2824098984u, 2157286784u, 2853442580u, 2526412800u, 2863272980u, 2689618080u, 2695210400u, 2516582400u,
		1082146944u, 2846402984u, 2863311428u, 709513812u
	};

	private static readonly byte[] Anchor2 = new byte[64]
	{
		15, 15, 15, 15, 15, 15, 15, 15, 15, 15,
		15, 15, 15, 15, 15, 15, 15, 2, 8, 2,
		2, 8, 8, 15, 2, 8, 2, 2, 8, 8,
		2, 2, 15, 15, 6, 8, 2, 8, 15, 15,
		2, 8, 2, 2, 2, 15, 15, 6, 6, 2,
		6, 8, 15, 15, 2, 2, 15, 15, 15, 15,
		15, 2, 2, 15
	};

	private static readonly byte[] Anchor3a = new byte[64]
	{
		3, 3, 15, 15, 8, 3, 15, 15, 8, 8,
		6, 6, 6, 5, 3, 3, 3, 3, 8, 15,
		3, 3, 6, 10, 5, 8, 8, 6, 8, 5,
		15, 15, 8, 15, 3, 5, 6, 10, 8, 15,
		15, 3, 15, 5, 15, 15, 15, 15, 3, 15,
		5, 5, 5, 8, 5, 10, 5, 10, 8, 13,
		15, 12, 3, 3
	};

	private static readonly byte[] Anchor3b = new byte[64]
	{
		15, 8, 8, 3, 15, 15, 3, 8, 15, 15,
		15, 15, 15, 15, 15, 8, 15, 8, 15, 3,
		15, 8, 15, 8, 3, 15, 6, 10, 15, 15,
		10, 8, 15, 3, 15, 10, 10, 8, 9, 10,
		6, 15, 8, 15, 3, 6, 6, 8, 15, 3,
		15, 15, 15, 15, 15, 15, 15, 15, 15, 15,
		3, 15, 15, 8
	};

	private static readonly int[] W2 = new int[4] { 0, 21, 43, 64 };

	private static readonly int[] W3 = new int[8] { 0, 9, 18, 27, 37, 46, 55, 64 };

	private static readonly int[] W4 = new int[16]
	{
		0, 4, 9, 13, 17, 21, 26, 30, 34, 38,
		43, 47, 51, 55, 60, 64
	};

	private static readonly Mode[] Modes = new Mode[8]
	{
		new Mode(3, 4, 0, 0, 4, 0, 1, 0, 3, 0),
		new Mode(2, 6, 0, 0, 6, 0, 0, 1, 3, 0),
		new Mode(3, 6, 0, 0, 5, 0, 0, 0, 2, 0),
		new Mode(2, 6, 0, 0, 7, 0, 1, 0, 2, 0),
		new Mode(1, 0, 2, 1, 5, 6, 0, 0, 2, 3),
		new Mode(1, 0, 2, 0, 7, 8, 0, 0, 2, 2),
		new Mode(1, 0, 0, 0, 7, 7, 1, 0, 4, 0),
		new Mode(2, 6, 0, 0, 5, 5, 1, 0, 2, 0)
	};

	private static int[] WeightsOf(int bits)
	{
		return bits switch
		{
			3 => W3, 
			2 => W2, 
			_ => W4, 
		};
	}

	private static int SubsetOf(int ns, int shape, int pixel)
	{
		return ns switch
		{
			2 => (Partition2[shape] >> pixel) & 1, 
			1 => 0, 
			_ => (int)((Partition3[shape] >> pixel * 2) & 3), 
		};
	}

	private static bool IsAnchor(int ns, int shape, int pixel)
	{
		if (pixel != 0 && (ns != 2 || pixel != Anchor2[shape]))
		{
			if (ns == 3)
			{
				if (pixel != Anchor3a[shape])
				{
					return pixel == Anchor3b[shape];
				}
				return true;
			}
			return false;
		}
		return true;
	}

	private static int Unquantize(int v, int bits)
	{
		if (bits < 8)
		{
			return (v << 8 - bits) | (v >> 2 * bits - 8);
		}
		return v;
	}

	private static int Interp(int e0, int e1, int w)
	{
		return e0 * (64 - w) + e1 * w + 32 >> 6;
	}

	public static void DecodeBlock(ReadOnlySpan<byte> block, Span<byte> out64)
	{
		int i;
		for (i = 0; i < 8 && ((block[0] >> i) & 1) == 0; i++)
		{
		}
		if (i == 8)
		{
			out64.Slice(0, 64).Clear();
			return;
		}
		Mode mode = Modes[i];
		Bits bits = new Bits(block);
		bits.Read(i + 1);
		int shape = bits.Read(mode.Pb);
		int num = bits.Read(mode.Rb);
		int num2 = bits.Read(mode.Isb);
		int num3 = mode.Ns * 2;
		Span<int> span = stackalloc int[24];
		for (int j = 0; j < 3; j++)
		{
			for (int k = 0; k < num3; k++)
			{
				span[j * 6 + k] = bits.Read(mode.Cb);
			}
		}
		for (int l = 0; l < num3; l++)
		{
			span[18 + l] = ((mode.Ab > 0) ? bits.Read(mode.Ab) : 255);
		}
		int num4 = mode.Cb;
		int num5 = mode.Ab;
		if (mode.Epb != 0)
		{
			for (int m = 0; m < num3; m++)
			{
				int num6 = bits.Read(1);
				for (int n = 0; n < 3; n++)
				{
					span[n * 6 + m] = (span[n * 6 + m] << 1) | num6;
				}
				if (mode.Ab > 0)
				{
					span[18 + m] = (span[18 + m] << 1) | num6;
				}
			}
			num4++;
			if (mode.Ab > 0)
			{
				num5++;
			}
		}
		else if (mode.Spb != 0)
		{
			for (int num7 = 0; num7 < mode.Ns; num7++)
			{
				int num8 = bits.Read(1);
				for (int num9 = num7 * 2; num9 <= num7 * 2 + 1; num9++)
				{
					for (int num10 = 0; num10 < 3; num10++)
					{
						span[num10 * 6 + num9] = (span[num10 * 6 + num9] << 1) | num8;
					}
				}
			}
			num4++;
		}
		for (int num11 = 0; num11 < num3; num11++)
		{
			for (int num12 = 0; num12 < 3; num12++)
			{
				span[num12 * 6 + num11] = Unquantize(span[num12 * 6 + num11], num4);
			}
			span[18 + num11] = ((mode.Ab > 0) ? Unquantize(span[18 + num11], num5) : 255);
		}
		Span<int> span2 = stackalloc int[16];
		Span<int> span3 = stackalloc int[16];
		for (int num13 = 0; num13 < 16; num13++)
		{
			span2[num13] = bits.Read(mode.Ib - (IsAnchor(mode.Ns, shape, num13) ? 1 : 0));
		}
		if (mode.Ib2 > 0)
		{
			for (int num14 = 0; num14 < 16; num14++)
			{
				span3[num14] = bits.Read(mode.Ib2 - ((num14 == 0) ? 1 : 0));
			}
		}
		for (int num15 = 0; num15 < 16; num15++)
		{
			int num16 = SubsetOf(mode.Ns, shape, num15) * 2;
			int num17 = num16 + 1;
			int num18 = span2[num15];
			int num19 = num18;
			int[] array = WeightsOf(mode.Ib);
			int[] array2 = array;
			if (mode.Ib2 > 0)
			{
				if (num2 != 0)
				{
					num18 = span3[num15];
					array = WeightsOf(mode.Ib2);
				}
				else
				{
					num19 = span3[num15];
					array2 = WeightsOf(mode.Ib2);
				}
			}
			int num20 = num15 * 4;
			for (int num21 = 0; num21 < 3; num21++)
			{
				out64[num20 + num21] = (byte)Interp(span[num21 * 6 + num16], span[num21 * 6 + num17], array[num18]);
			}
			out64[num20 + 3] = (byte)Interp(span[18 + num16], span[18 + num17], array2[num19]);
			if (num != 0)
			{
				int num22 = num - 1;
				ref byte reference = ref out64[num20 + num22];
				ref byte reference2 = ref out64[num20 + 3];
				byte b = out64[num20 + 3];
				byte b2 = out64[num20 + num22];
				reference = b;
				reference2 = b2;
			}
		}
	}

	public static byte[] Decode(ReadOnlySpan<byte> data, int width, int height)
	{
		int num = Math.Max(1, (width + 3) / 4);
		int num2 = Math.Max(1, (height + 3) / 4);
		if (data.Length < num * num2 * 16)
		{
			throw new ArgumentException($"BC7 {width}×{height}: нужно {num * num2 * 16} байт, пришло {data.Length}.");
		}
		byte[] array = new byte[width * height * 4];
		Span<byte> @out = stackalloc byte[64];
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				DecodeBlock(data.Slice((i * num + j) * 16, 16), @out);
				for (int k = 0; k < 16; k++)
				{
					int num3 = j * 4 + (k & 3);
					int num4 = i * 4 + (k >> 2);
					if (num3 < width && num4 < height)
					{
						@out.Slice(k * 4, 4).CopyTo(array.AsSpan((num4 * width + num3) * 4, 4));
					}
				}
			}
		}
		return array;
	}

	public static byte[] Encode(byte[] rgba, int width, int height)
	{
		int bx = Math.Max(1, (width + 3) / 4);
		int num = Math.Max(1, (height + 3) / 4);
		byte[] output = new byte[bx * num * 16];
		if (num >= 16 && (long)bx * (long)num >= 1024)
		{
			BackgroundWork.For(0, num, (int row) =>
			{
				EncodeRow(rgba, width, height, row, bx, output);
			});
		}
		else
		{
			for (int num2 = 0; num2 < num; num2++)
			{
				EncodeRow(rgba, width, height, num2, bx, output);
			}
		}
		return output;
	}

	private static void EncodeRow(byte[] rgba, int width, int height, int row, int bx, byte[] output)
	{
		Span<byte> span = stackalloc byte[64];
		Span<byte> span2 = stackalloc byte[64];
		int num = -1;
		for (int i = 0; i < bx; i++)
		{
			BlockCodec.ReadBlock(rgba, width, height, i * 4, row * 4, span);
			int num2 = (row * bx + i) * 16;
			if (num >= 0 && span.SequenceEqual(span2))
			{
				Buffer.BlockCopy(output, num, output, num2, 16);
				continue;
			}
			EncodeBlock(span, output.AsSpan(num2, 16));
			span.CopyTo(span2);
			num = num2;
		}
	}

	private static int RoundHalfUp(double v)
	{
		return (int)Math.Floor(v + 0.5);
	}

	private static double ClampByte(double v)
	{
		if (!(v < 0.0))
		{
			if (!(v > 255.0))
			{
				return v;
			}
			return 255.0;
		}
		return 0.0;
	}

	private static int QuantizeEndpoint(ReadOnlySpan<double> point, Span<int> codes, int offset)
	{
		double num = double.PositiveInfinity;
		int num2 = 0;
		for (int i = 0; i < 2; i++)
		{
			double num3 = 0.0;
			for (int j = 0; j < 4; j++)
			{
				double num4 = ClampByte(point[j]);
				int num5 = (Math.Clamp(RoundHalfUp((num4 - (double)i) / 2.0), 0, 127) << 1) | i;
				num3 += ((double)num5 - num4) * ((double)num5 - num4);
			}
			if (num3 < num)
			{
				num = num3;
				num2 = i;
			}
		}
		for (int k = 0; k < 4; k++)
		{
			codes[offset + k] = Math.Clamp(RoundHalfUp((ClampByte(point[k]) - (double)num2) / 2.0), 0, 127);
		}
		return num2;
	}

	private static long AssignIndices(ReadOnlySpan<byte> px, ReadOnlySpan<int> codes, int bit0, int bit1, Span<int> palette, Span<int> indices)
	{
		for (int i = 0; i < 16; i++)
		{
			int num = W4[i];
			for (int j = 0; j < 4; j++)
			{
				int num2 = (codes[j] << 1) | bit0;
				int num3 = (codes[4 + j] << 1) | bit1;
				palette[i * 4 + j] = (64 - num) * num2 + num * num3 + 32 >> 6;
			}
		}
		long num4 = 0L;
		for (int k = 0; k < 16; k++)
		{
			long num5 = long.MaxValue;
			int num6 = 0;
			int num7 = k * 4;
			for (int l = 0; l < 16; l++)
			{
				int num8 = l * 4;
				int num9 = palette[num8] - px[num7];
				int num10 = palette[num8 + 1] - px[num7 + 1];
				int num11 = palette[num8 + 2] - px[num7 + 2];
				int num12 = palette[num8 + 3] - px[num7 + 3];
				long num13 = num9 * num9 + num10 * num10 + num11 * num11 + num12 * num12;
				if (num13 < num5)
				{
					num5 = num13;
					num6 = l;
				}
			}
			indices[k] = num6;
			num4 += num5;
		}
		return num4;
	}

	private static bool Refit(ReadOnlySpan<byte> px, ReadOnlySpan<int> indices, Span<double> low, Span<double> high)
	{
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		Span<double> span = stackalloc double[4];
		Span<double> span2 = stackalloc double[4];
		for (int i = 0; i < 16; i++)
		{
			double num4 = (double)W4[indices[i]] / 64.0;
			double num5 = 1.0 - num4;
			num += num5 * num5;
			num2 += num5 * num4;
			num3 += num4 * num4;
			for (int j = 0; j < 4; j++)
			{
				span[j] += num5 * (double)(int)px[i * 4 + j];
				span2[j] += num4 * (double)(int)px[i * 4 + j];
			}
		}
		double num6 = num * num3 - num2 * num2;
		if (Math.Abs(num6) < 1E-06)
		{
			return false;
		}
		for (int k = 0; k < 4; k++)
		{
			low[k] = (span[k] * num3 - span2[k] * num2) / num6;
			high[k] = (span2[k] * num - span[k] * num2) / num6;
		}
		return true;
	}

	private static void EncodeBlock(ReadOnlySpan<byte> px, Span<byte> out16)
	{
		Span<double> span = stackalloc double[4];
		for (int i = 0; i < 16; i++)
		{
			for (int j = 0; j < 4; j++)
			{
				span[j] += (double)(int)px[i * 4 + j] / 16.0;
			}
		}
		Span<double> span2 = stackalloc double[16];
		for (int k = 0; k < 16; k++)
		{
			for (int l = 0; l < 4; l++)
			{
				double num = (double)(int)px[k * 4 + l] - span[l];
				for (int m = l; m < 4; m++)
				{
					span2[l * 4 + m] += num * ((double)(int)px[k * 4 + m] - span[m]);
				}
			}
		}
		for (int n = 0; n < 4; n++)
		{
			for (int num2 = 0; num2 < n; num2++)
			{
				span2[n * 4 + num2] = span2[num2 * 4 + n];
			}
		}
		Span<double> span3 = stackalloc double[4] { 1.0, 1.0, 1.0, 0.25 };
		Span<double> span4 = stackalloc double[4];
		for (int num3 = 0; num3 < 8; num3++)
		{
			double num4 = 0.0;
			for (int num5 = 0; num5 < 4; num5++)
			{
				span4[num5] = span2[num5 * 4] * span3[0] + span2[num5 * 4 + 1] * span3[1] + span2[num5 * 4 + 2] * span3[2] + span2[num5 * 4 + 3] * span3[3];
				num4 += span4[num5] * span4[num5];
			}
			num4 = Math.Sqrt(num4);
			if (num4 < 1E-09)
			{
				break;
			}
			for (int num6 = 0; num6 < 4; num6++)
			{
				span3[num6] = span4[num6] / num4;
			}
		}
		double num7 = double.PositiveInfinity;
		double num8 = double.NegativeInfinity;
		for (int num9 = 0; num9 < 16; num9++)
		{
			double num10 = 0.0;
			for (int num11 = 0; num11 < 4; num11++)
			{
				num10 += ((double)(int)px[num9 * 4 + num11] - span[num11]) * span3[num11];
			}
			if (num10 < num7)
			{
				num7 = num10;
			}
			if (num10 > num8)
			{
				num8 = num10;
			}
		}
		Span<double> span5 = stackalloc double[4];
		Span<double> span6 = stackalloc double[4];
		for (int num12 = 0; num12 < 4; num12++)
		{
			span5[num12] = span[num12] + span3[num12] * num7;
			span6[num12] = span[num12] + span3[num12] * num8;
		}
		Span<int> span7 = stackalloc int[8];
		Span<int> span8 = stackalloc int[8];
		Span<int> palette = stackalloc int[64];
		Span<int> span9 = stackalloc int[16];
		Span<int> span10 = stackalloc int[16];
		int num13 = QuantizeEndpoint(span5, span7, 0);
		int num14 = QuantizeEndpoint(span6, span7, 4);
		long num15 = AssignIndices(px, span7, num13, num14, palette, span9);
		span9.CopyTo(span10);
		span7.CopyTo(span8);
		int bit = num13;
		int bit2 = num14;
		if (num15 > 0 && Refit(px, span9, span5, span6))
		{
			num13 = QuantizeEndpoint(span5, span7, 0);
			num14 = QuantizeEndpoint(span6, span7, 4);
			if (AssignIndices(px, span7, num13, num14, palette, span9) < num15)
			{
				span9.CopyTo(span10);
				span7.CopyTo(span8);
				bit = num13;
				bit2 = num14;
			}
		}
		WriteMode6(out16, span8, bit, bit2, span10);
	}

	private static void WriteMode6(Span<byte> out16, Span<int> codes, int bit0, int bit1, Span<int> indices)
	{
		if (indices[0] >= 8)
		{
			for (int i = 0; i < 4; i++)
			{
				ref int reference = ref codes[i];
				ref int reference2 = ref codes[4 + i];
				int num = codes[4 + i];
				int num2 = codes[i];
				reference = num;
				reference2 = num2;
			}
			int num3 = bit1;
			bit1 = bit0;
			bit0 = num3;
			for (int j = 0; j < 16; j++)
			{
				indices[j] = 15 - indices[j];
			}
		}
		out16.Clear();
		int bit2 = 0;
		Put(out16, 64, 7);
		for (int k = 0; k < 4; k++)
		{
			Put(out16, codes[k], 7);
			Put(out16, codes[4 + k], 7);
		}
		Put(out16, bit0, 1);
		Put(out16, bit1, 1);
		for (int l = 0; l < 16; l++)
		{
			Put(out16, indices[l], (l == 0) ? 3 : 4);
		}
		void Put(Span<byte> o, int value, int count)
		{
			int num4 = 0;
			while (num4 < count)
			{
				if (((value >> num4) & 1) != 0)
				{
					o[bit2 >> 3] |= (byte)(1 << (bit2 & 7));
				}
				num4++;
				bit2++;
			}
		}
	}
}
