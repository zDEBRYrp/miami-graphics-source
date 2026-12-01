using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;

namespace MiamiGraphics.Core.Services.BloodPreview;

internal static class PillowDds
{
	public sealed class Image
	{
		public int Width;

		public int Height;

		public byte[] Rgba = Array.Empty<byte>();
	}

	private sealed class PillowException : Exception
	{
		public PillowException(string m)
			: base(m)
		{
		}
	}

	private static class Bc7
	{
		private static readonly byte[,] Modes = new byte[8, 10]
		{
			{ 3, 4, 0, 0, 4, 0, 1, 0, 3, 0 },
			{ 2, 6, 0, 0, 6, 0, 0, 1, 3, 0 },
			{ 3, 6, 0, 0, 5, 0, 0, 0, 2, 0 },
			{ 2, 6, 0, 0, 7, 0, 1, 0, 2, 0 },
			{ 1, 0, 2, 1, 5, 6, 0, 0, 2, 3 },
			{ 1, 0, 2, 0, 7, 8, 0, 0, 2, 2 },
			{ 1, 0, 0, 0, 7, 7, 1, 0, 4, 0 },
			{ 2, 6, 0, 0, 5, 5, 1, 0, 2, 0 }
		};

		private static readonly ushort[] Si2 = new ushort[64]
		{
			52428, 34952, 61166, 60616, 51328, 65260, 65224, 60544, 51200, 65516,
			65152, 59392, 65512, 65280, 65520, 61440, 63248, 142, 28928, 2254,
			140, 29456, 12544, 36046, 2188, 12560, 26214, 13932, 6120, 4080,
			29070, 14748, 43690, 61680, 23130, 13260, 15420, 21930, 38550, 42330,
			29646, 5064, 12876, 15324, 27030, 49980, 39270, 1632, 626, 1252,
			20032, 10016, 51510, 37740, 14790, 25500, 37686, 40134, 33150, 59160,
			52464, 4044, 30532, 60962
		};

		private static readonly uint[] Si3 = new uint[64]
		{
			2858963024u, 1784303680u, 1515864576u, 1414570152u, 2779054080u, 2694860880u, 1431675040u, 1515868240u, 2857697280u, 2857719040u,
			2863289600u, 2425393296u, 2492765332u, 2762253476u, 2846200912u, 705315408u, 2777960512u, 172118100u, 2779096320u, 1436590240u,
			2829603924u, 1785348160u, 2762231808u, 437912832u, 5285028u, 2862977168u, 342452500u, 1768494080u, 2693105056u, 2860651540u,
			1352967248u, 1784283648u, 2846195712u, 1351655592u, 2829094992u, 606348324u, 11162880u, 613566756u, 608801316u, 1352993360u,
			1342874960u, 2863285316u, 1717960704u, 2778768800u, 1352683680u, 1764256040u, 1152035396u, 1717986816u, 2856600644u, 1420317864u,
			2508232064u, 2526451200u, 2824098984u, 2157286784u, 2853442580u, 2526412800u, 2863272980u, 2689618080u, 2695210400u, 2516582400u,
			1082146944u, 2846402984u, 2863311428u, 709513812u
		};

		private static readonly byte[] Ai0 = new byte[64]
		{
			15, 15, 15, 15, 15, 15, 15, 15, 15, 15,
			15, 15, 15, 15, 15, 15, 15, 2, 8, 2,
			2, 8, 8, 15, 2, 8, 2, 2, 8, 8,
			2, 2, 15, 15, 6, 8, 2, 8, 15, 15,
			2, 8, 2, 2, 2, 15, 15, 6, 6, 2,
			6, 8, 15, 15, 2, 2, 15, 15, 15, 15,
			15, 2, 2, 15
		};

		private static readonly byte[] Ai1 = new byte[64]
		{
			3, 3, 15, 15, 8, 3, 15, 15, 8, 8,
			6, 6, 6, 5, 3, 3, 3, 3, 8, 15,
			3, 3, 6, 10, 5, 8, 8, 6, 8, 5,
			15, 15, 8, 15, 3, 5, 6, 10, 8, 15,
			15, 3, 15, 5, 15, 15, 15, 15, 3, 15,
			5, 5, 5, 8, 5, 10, 5, 10, 8, 13,
			15, 12, 3, 3
		};

		private static readonly byte[] Ai2 = new byte[64]
		{
			15, 8, 8, 3, 15, 15, 3, 8, 15, 15,
			15, 15, 15, 15, 15, 8, 15, 8, 15, 3,
			15, 8, 15, 8, 3, 15, 6, 10, 15, 15,
			10, 8, 15, 3, 15, 10, 10, 8, 9, 10,
			6, 15, 8, 15, 3, 6, 6, 8, 15, 3,
			15, 15, 15, 15, 15, 15, 15, 15, 15, 15,
			3, 15, 15, 8
		};

		private static readonly byte[] W2 = new byte[4] { 0, 21, 43, 64 };

		private static readonly byte[] W3 = new byte[8] { 0, 9, 18, 27, 37, 46, 55, 64 };

		private static readonly byte[] W4 = new byte[16]
		{
			0, 4, 9, 13, 17, 21, 26, 30, 34, 38,
			43, 47, 51, 55, 60, 64
		};

		private static byte[] Weights(int n)
		{
			return n switch
			{
				3 => W3, 
				2 => W2, 
				_ => W4, 
			};
		}

		private static int Bits(byte[] s, int at, int bit, int count)
		{
			if (count == 0)
			{
				return 0;
			}
			int num = bit >> 3;
			bit &= 7;
			if (bit + count <= 8)
			{
				return (s[at + num] >> bit) & ((1 << count) - 1);
			}
			return ((s[at + num] | (s[at + num + 1] << 8)) >> bit) & ((1 << count) - 1);
		}

		private static int Subset(int ns, int partition, int n)
		{
			return ns switch
			{
				3 => (int)(3 & (Si3[partition] >> 2 * n)), 
				2 => 1 & (Si2[partition] >> n), 
				_ => 0, 
			};
		}

		private static byte Expand(int v, int bits)
		{
			v = (v << 8 - bits) & 0xFF;
			return (byte)(v | (v >> bits));
		}

		public static void DecodeBlock(byte[] col, byte[] s, int at)
		{
			int num = s[at];
			if (num == 0)
			{
				for (int i = 0; i < 16; i++)
				{
					col[i * 4] = (col[i * 4 + 1] = (col[i * 4 + 2] = 0));
					col[i * 4 + 3] = byte.MaxValue;
				}
				return;
			}
			int bit = 0;
			while ((num & (1 << bit++)) == 0)
			{
			}
			num = bit - 1;
			int num2 = Modes[num, 0];
			int n = Modes[num, 1];
			int n2 = Modes[num, 2];
			byte n3 = Modes[num, 3];
			int num3 = Modes[num, 4];
			int num4 = Modes[num, 5];
			int num5 = Modes[num, 6];
			int num6 = Modes[num, 7];
			int num7 = Modes[num, 8];
			int num8 = Modes[num, 9];
			byte[] array = Weights(num7);
			byte[] array2 = Weights((num4 != 0 && num8 != 0) ? num8 : num7);
			int num9 = Load(n);
			int num10 = Load(n2);
			int num11 = Load(n3);
			int num12 = num2 << 1;
			int[,] array3 = new int[6, 4];
			for (int j = 0; j < 3; j++)
			{
				for (int k = 0; k < num12; k++)
				{
					array3[k, j] = Load(num3);
				}
			}
			for (int l = 0; l < num12; l++)
			{
				array3[l, 3] = ((num4 != 0) ? Load(num4) : 255);
			}
			if (num5 != 0)
			{
				num3++;
				if (num4 != 0)
				{
					num4++;
				}
				for (int m = 0; m < num12; m++)
				{
					int num13 = Load(1);
					for (int num14 = 0; num14 < 3; num14++)
					{
						array3[m, num14] = ((array3[m, num14] << 1) | num13) & 0xFF;
					}
					if (num4 != 0)
					{
						array3[m, 3] = ((array3[m, 3] << 1) | num13) & 0xFF;
					}
				}
			}
			if (num6 != 0)
			{
				num3++;
				if (num4 != 0)
				{
					num4++;
				}
				for (int num15 = 0; num15 < num12; num15 += 2)
				{
					int num16 = Load(1);
					for (int num17 = 0; num17 < 2; num17++)
					{
						for (int num18 = 0; num18 < 3; num18++)
						{
							array3[num15 + num17, num18] = ((array3[num15 + num17, num18] << 1) | num16) & 0xFF;
						}
						if (num4 != 0)
						{
							array3[num15 + num17, 3] = ((array3[num15 + num17, 3] << 1) | num16) & 0xFF;
						}
					}
				}
			}
			for (int num19 = 0; num19 < num12; num19++)
			{
				for (int num20 = 0; num20 < 3; num20++)
				{
					array3[num19, num20] = Expand(array3[num19, num20], num3);
				}
				if (num4 != 0)
				{
					array3[num19, 3] = Expand(array3[num19, 3], num4);
				}
			}
			int num21 = bit;
			int num22 = num21 + 16 * num7 - num2;
			for (int num23 = 0; num23 < 16; num23++)
			{
				int num24 = Subset(num2, num9, num23) << 1;
				int num25 = num7;
				if (num23 == 0)
				{
					num25--;
				}
				else
				{
					switch (num2)
					{
					case 2:
						if (num23 == Ai0[num9])
						{
							num25--;
						}
						break;
					case 3:
						if (num23 == Ai1[num9])
						{
							num25--;
						}
						else if (num23 == Ai2[num9])
						{
							num25--;
						}
						break;
					}
				}
				int num26 = Bits(s, at, num21, num25);
				num21 += num25;
				int num29;
				int num30;
				if (num4 != 0 && num8 != 0)
				{
					int num27 = num8;
					if (num23 == 0)
					{
						num27--;
					}
					int num28 = Bits(s, at, num22, num27);
					num22 += num27;
					if (num11 != 0)
					{
						num29 = array2[num28];
						num30 = array[num26];
					}
					else
					{
						num29 = array[num26];
						num30 = array2[num28];
					}
				}
				else
				{
					num29 = (num30 = array[num26]);
				}
				int num31 = 64 - num29;
				int num32 = 64 - num30;
				int num33 = num23 * 4;
				col[num33] = (byte)(num31 * array3[num24, 0] + num29 * array3[num24 + 1, 0] + 32 >> 6);
				col[num33 + 1] = (byte)(num31 * array3[num24, 1] + num29 * array3[num24 + 1, 1] + 32 >> 6);
				col[num33 + 2] = (byte)(num31 * array3[num24, 2] + num29 * array3[num24 + 1, 2] + 32 >> 6);
				col[num33 + 3] = (byte)(num32 * array3[num24, 3] + num30 * array3[num24 + 1, 3] + 32 >> 6);
				int num34 = num10 switch
				{
					1 => 0, 
					2 => 1, 
					3 => 2, 
					_ => -1, 
				};
				if (num34 >= 0)
				{
					ref byte reference = ref col[num33 + num34];
					ref byte reference2 = ref col[num33 + 3];
					byte b = col[num33 + 3];
					byte b2 = col[num33 + num34];
					reference = b;
					reference2 = b2;
				}
			}
			int Load(int num35)
			{
				int result = Bits(s, at, bit, num35);
				bit += num35;
				return result;
			}
		}
	}

	private const uint DDPF_ALPHAPIXELS = 1u;

	private const uint DDPF_FOURCC = 4u;

	private const uint DDPF_PALETTEINDEXED8 = 32u;

	private const uint DDPF_RGB = 64u;

	private const uint DDPF_LUMINANCE = 131072u;

	private static readonly int[] Filters = new int[3] { 2, 1, 4 };

	private static readonly uint[] CrcTable = MakeCrcTable();

	private static uint FourCC(string s)
	{
		return s[0] | ((uint)s[1] << 8) | ((uint)s[2] << 16) | ((uint)s[3] << 24);
	}

	public static Image? Decode(byte[] f, out string? error)
	{
		error = null;
		try
		{
			return DecodeCore(f);
		}
		catch (PillowException ex)
		{
			error = ex.Message;
			return null;
		}
		catch (Exception ex2)
		{
			error = ex2.GetType().Name + ": " + ex2.Message;
			return null;
		}
	}

	private static Image DecodeCore(byte[] f)
	{
		if (f.Length < 4 || f[0] != 68 || f[1] != 68 || f[2] != 83 || f[3] != 32)
		{
			throw new PillowException("cannot identify image file");
		}
		uint num = U32(f, 4);
		if (num != 124)
		{
			throw new PillowException($"Unsupported header size {num}");
		}
		if (f.Length < 128)
		{
			throw new PillowException($"Incomplete header: {Math.Max(0, f.Length - 8)} bytes");
		}
		int num2 = (int)U32(f, 12);
		int num3 = (int)U32(f, 16);
		uint num4 = U32(f, 80);
		uint num5 = U32(f, 84);
		uint num6 = U32(f, 88);
		int num7 = 128;
		Image image = new Image
		{
			Width = num3,
			Height = num2,
			Rgba = new byte[checked(num3 * num2 * 4)]
		};
		if ((num4 & 0x40) != 0)
		{
			int num8 = (((num4 & 1) != 0) ? 4 : 3);
			uint[] array = new uint[num8];
			for (int i = 0; i < num8; i++)
			{
				array[i] = U32(f, 92 + i * 4);
			}
			DecodeRgbMasks(f, num7, (int)num6, array, image);
			return image;
		}
		if ((num4 & 0x20000) != 0)
		{
			switch (num6)
			{
			case 8u:
				Raw(f, num7, image, 1);
				return image;
			case 16u:
				if ((num4 & 1) != 0)
				{
					Raw(f, num7, image, 2);
					return image;
				}
				break;
			}
			throw new PillowException($"Unsupported bitcount {num6} for {num4}");
		}
		if ((num4 & 0x20) != 0)
		{
			throw new PillowException("palette DDS is not supported");
		}
		if ((num4 & 4) != 0)
		{
			bool bc5s = false;
			int n;
			if (num5 == FourCC("DXT1"))
			{
				n = 1;
			}
			else if (num5 == FourCC("DXT3"))
			{
				n = 2;
			}
			else if (num5 == FourCC("DXT5"))
			{
				n = 3;
			}
			else if (num5 == FourCC("BC4U") || num5 == FourCC("ATI1"))
			{
				n = 4;
			}
			else if (num5 == FourCC("BC5S"))
			{
				n = 5;
				bc5s = true;
			}
			else if (num5 == FourCC("BC5U") || num5 == FourCC("ATI2"))
			{
				n = 5;
			}
			else
			{
				if (num5 != FourCC("DX10"))
				{
					throw new PillowException($"Unimplemented pixel format {num5}");
				}
				num7 += 20;
				uint num9 = U32(f, 128);
				switch (num9)
				{
				case 70u:
				case 71u:
					n = 1;
					break;
				case 73u:
				case 74u:
					n = 2;
					break;
				case 76u:
				case 77u:
					n = 3;
					break;
				case 79u:
				case 80u:
					n = 4;
					break;
				case 82u:
				case 83u:
					n = 5;
					break;
				case 84u:
					n = 5;
					bc5s = true;
					break;
				case 97u:
				case 98u:
				case 99u:
					n = 7;
					break;
				case 27u:
				case 28u:
				case 29u:
					Raw(f, num7, image, 4);
					return image;
				default:
					throw new PillowException($"Unimplemented DXGI format {num9}");
				}
			}
			DecodeBcn(f, num7, n, bc5s, image);
			return image;
		}
		throw new PillowException($"Unknown pixel format flags {num4}");
	}

	private static uint U32(byte[] b, int o)
	{
		return BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o, 4));
	}

	private static void DecodeRgbMasks(byte[] f, int offset, int bitcount, uint[] masks, Image im)
	{
		int num = bitcount / 8;
		if (num == 0)
		{
			return;
		}
		int[] array = new int[masks.Length];
		uint[] array2 = new uint[masks.Length];
		for (int i = 0; i < masks.Length; i++)
		{
			uint num2 = masks[i];
			int j = 0;
			if (num2 != 0)
			{
				for (; j < 31 && num2 >> j + 1 << j + 1 == num2; j++)
				{
				}
			}
			array[i] = j;
			array2[i] = num2 >> j;
		}
		int num3 = im.Width * im.Height;
		for (int k = 0; k < num3; k++)
		{
			int num4 = offset + k * num;
			if (num4 + num > f.Length)
			{
				throw new PillowException("not enough image data");
			}
			ulong num5 = 0uL;
			for (int l = 0; l < num && l < 8; l++)
			{
				num5 |= (ulong)f[num4 + l] << 8 * l;
			}
			byte b = 0;
			byte b2 = 0;
			byte b3 = 0;
			byte b4 = byte.MaxValue;
			for (int m = 0; m < masks.Length; m++)
			{
				ulong num6 = num5 & masks[m];
				byte b5 = (byte)((array2[m] != 0) ? ((byte)(int)((double)(num6 >> array[m]) / (double)array2[m] * 255.0)) : 0);
				switch (m)
				{
				case 0:
					b = b5;
					break;
				case 1:
					b2 = b5;
					break;
				case 2:
					b3 = b5;
					break;
				default:
					b4 = b5;
					break;
				}
			}
			int num7 = k * 4;
			im.Rgba[num7] = b;
			im.Rgba[num7 + 1] = b2;
			im.Rgba[num7 + 2] = b3;
			im.Rgba[num7 + 3] = b4;
		}
	}

	private static void Raw(byte[] f, int offset, Image im, int bpp)
	{
		int num = im.Width * im.Height;
		if (offset + (long)num * (long)bpp > f.Length)
		{
			throw new PillowException("image file is truncated");
		}
		for (int i = 0; i < num; i++)
		{
			int num2 = offset + i * bpp;
			int num3 = i * 4;
			switch (bpp)
			{
			case 1:
				im.Rgba[num3] = (im.Rgba[num3 + 1] = (im.Rgba[num3 + 2] = f[num2]));
				im.Rgba[num3 + 3] = byte.MaxValue;
				break;
			case 2:
				im.Rgba[num3] = (im.Rgba[num3 + 1] = (im.Rgba[num3 + 2] = f[num2]));
				im.Rgba[num3 + 3] = f[num2 + 1];
				break;
			default:
				Buffer.BlockCopy(f, num2, im.Rgba, num3, 4);
				break;
			}
		}
	}

	private static void DecodeBcn(byte[] f, int offset, int n, bool bc5s, Image im)
	{
		bool flag = ((n == 1 || n == 4) ? true : false);
		int num = (flag ? 8 : 16);
		int num2 = (im.Width + 3) / 4;
		int num3 = (im.Height + 3) / 4;
		if (offset + (long)num2 * (long)num3 * num > f.Length)
		{
			throw new PillowException("image file is truncated");
		}
		byte[] array = new byte[64];
		int num4 = offset;
		for (int i = 0; i < num3; i++)
		{
			int num5 = 0;
			while (num5 < num2)
			{
				Array.Clear(array);
				switch (n)
				{
				case 1:
					Bc1Color(array, f, num4, separateAlpha: false);
					break;
				case 2:
				{
					Bc1Color(array, f, num4 + 8, separateAlpha: true);
					for (int k = 0; k < 16; k++)
					{
						int num6 = k * 4;
						int num7 = num6 >> 3;
						int num8 = 0xF & (f[num4 + num7] >> (num6 & 7));
						array[k * 4 + 3] = (byte)((num8 << 4) | num8);
					}
					break;
				}
				case 3:
					Bc1Color(array, f, num4 + 8, separateAlpha: true);
					Bc3Alpha(array, f, num4, 3, sign: false);
					break;
				case 4:
				{
					Bc3Alpha(array, f, num4, 0, sign: false);
					for (int l = 0; l < 16; l++)
					{
						array[l * 4 + 1] = (array[l * 4 + 2] = array[l * 4]);
						array[l * 4 + 3] = byte.MaxValue;
					}
					break;
				}
				case 5:
				{
					Bc3Alpha(array, f, num4, 0, bc5s);
					Bc3Alpha(array, f, num4 + 8, 1, bc5s);
					for (int j = 0; j < 16; j++)
					{
						array[j * 4 + 2] = 0;
						array[j * 4 + 3] = byte.MaxValue;
					}
					break;
				}
				case 7:
					Bc7.DecodeBlock(array, f, num4);
					break;
				}
				for (int m = 0; m < 4; m++)
				{
					int num9 = i * 4 + m;
					if (num9 >= im.Height)
					{
						break;
					}
					for (int num10 = 0; num10 < 4; num10++)
					{
						int num11 = num5 * 4 + num10;
						if (num11 >= im.Width)
						{
							break;
						}
						Buffer.BlockCopy(array, (m * 4 + num10) * 4, im.Rgba, (num9 * im.Width + num11) * 4, 4);
					}
				}
				num5++;
				num4 += num;
			}
		}
	}

	private static void Decode565(int x, out int r, out int g, out int b)
	{
		r = (x & 0xF800) >> 8;
		r |= r >> 5;
		g = (x & 0x7E0) >> 3;
		g |= g >> 6;
		b = (x & 0x1F) << 3;
		b |= b >> 5;
	}

	private static void Bc1Color(byte[] col, byte[] s, int at, bool separateAlpha)
	{
		int num = s[at] | (s[at + 1] << 8);
		int num2 = s[at + 2] | (s[at + 3] << 8);
		uint num3 = U32(s, at + 4);
		Decode565(num, out var r, out var g, out var b);
		Decode565(num2, out var r2, out var g2, out var b2);
		Span<byte> span = stackalloc byte[16];
		span[0] = (byte)r;
		span[1] = (byte)g;
		span[2] = (byte)b;
		span[3] = byte.MaxValue;
		span[4] = (byte)r2;
		span[5] = (byte)g2;
		span[6] = (byte)b2;
		span[7] = byte.MaxValue;
		if ((num > num2) | separateAlpha)
		{
			span[8] = (byte)((2 * r + r2) / 3);
			span[9] = (byte)((2 * g + g2) / 3);
			span[10] = (byte)((2 * b + b2) / 3);
			span[11] = byte.MaxValue;
			span[12] = (byte)((r + 2 * r2) / 3);
			span[13] = (byte)((g + 2 * g2) / 3);
			span[14] = (byte)((b + 2 * b2) / 3);
			span[15] = byte.MaxValue;
		}
		else
		{
			span[8] = (byte)((r + r2) / 2);
			span[9] = (byte)((g + g2) / 2);
			span[10] = (byte)((b + b2) / 2);
			span[11] = byte.MaxValue;
			span[12] = 0;
			span[13] = 0;
			span[14] = 0;
			span[15] = 0;
		}
		for (int i = 0; i < 16; i++)
		{
			int num4 = (int)(3 & (num3 >> 2 * i));
			col[i * 4] = span[num4 * 4];
			col[i * 4 + 1] = span[num4 * 4 + 1];
			col[i * 4 + 2] = span[num4 * 4 + 2];
			col[i * 4 + 3] = span[num4 * 4 + 3];
		}
	}

	private static void Bc3Alpha(byte[] col, byte[] s, int at, int o, bool sign)
	{
		int num;
		int num2;
		if (sign)
		{
			num = (sbyte)s[at] + 128;
			num2 = (sbyte)s[at + 1] + 128;
		}
		else
		{
			num = s[at];
			num2 = s[at + 1];
		}
		int num3 = s[at + 2] | (s[at + 3] << 8) | (s[at + 4] << 16);
		int num4 = s[at + 5] | (s[at + 6] << 8) | (s[at + 7] << 16);
		Span<byte> span = stackalloc byte[8];
		span[0] = (byte)num;
		span[1] = (byte)num2;
		if (num > num2)
		{
			span[2] = (byte)((6 * num + num2) / 7);
			span[3] = (byte)((5 * num + 2 * num2) / 7);
			span[4] = (byte)((4 * num + 3 * num2) / 7);
			span[5] = (byte)((3 * num + 4 * num2) / 7);
			span[6] = (byte)((2 * num + 5 * num2) / 7);
			span[7] = (byte)((num + 6 * num2) / 7);
		}
		else
		{
			span[2] = (byte)((4 * num + num2) / 5);
			span[3] = (byte)((3 * num + 2 * num2) / 5);
			span[4] = (byte)((2 * num + 3 * num2) / 5);
			span[5] = (byte)((num + 4 * num2) / 5);
			span[6] = 0;
			span[7] = byte.MaxValue;
		}
		for (int i = 0; i < 8; i++)
		{
			col[4 * i + o] = span[7 & (num3 >> 3 * i)];
		}
		for (int j = 0; j < 8; j++)
		{
			col[4 * (8 + j) + o] = span[7 & (num4 >> 3 * j)];
		}
	}

	public static byte[] EncodePng(Image im)
	{
		int width = im.Width;
		int height = im.Height;
		int num = width * 4;
		using MemoryStream memoryStream = new MemoryStream();
		using (ZLibStream zLibStream = new ZLibStream(memoryStream, CompressionLevel.Optimal, leaveOpen: true))
		{
			byte[] array = new byte[num];
			byte[] array2 = new byte[num];
			byte[] array3 = new byte[num + 1];
			byte[] array4 = new byte[num + 1];
			for (int i = 0; i < height; i++)
			{
				Buffer.BlockCopy(im.Rgba, i * num, array2, 0, num);
				array3[0] = 0;
				long num2 = 0L;
				for (int j = 0; j < num; j++)
				{
					byte b = (array3[j + 1] = array2[j]);
					num2 += ((b < 128) ? b : (256 - b));
				}
				int[] filters = Filters;
				foreach (int num3 in filters)
				{
					if (num2 == 0L)
					{
						break;
					}
					array4[0] = (byte)num3;
					long num4 = 0L;
					for (int l = 0; l < num; l++)
					{
						int num5 = ((l >= 4) ? array2[l - 4] : 0);
						int num6 = array[l];
						int c = ((l >= 4) ? array[l - 4] : 0);
						int num7 = array2[l];
						byte b2 = (array4[l + 1] = (byte)(num3 switch
						{
							2 => (uint)(num7 - num6), 
							1 => (uint)(num7 - num5), 
							_ => (uint)(num7 - Paeth(num5, num6, c)), 
						}));
						num4 += ((b2 < 128) ? b2 : (256 - b2));
					}
					if (num4 < num2)
					{
						num2 = num4;
						Buffer.BlockCopy(array4, 0, array3, 0, num + 1);
					}
				}
				zLibStream.Write(array3, 0, num + 1);
				byte[] array5 = array2;
				array2 = array;
				array = array5;
			}
		}
		using MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(new byte[8] { 137, 80, 78, 71, 13, 10, 26, 10 });
		byte[] array6 = new byte[13];
		BinaryPrimitives.WriteInt32BigEndian(array6.AsSpan(0), width);
		BinaryPrimitives.WriteInt32BigEndian(array6.AsSpan(4), height);
		array6[8] = 8;
		array6[9] = 6;
		Chunk(memoryStream2, "IHDR", array6);
		byte[] array7 = memoryStream.ToArray();
		int num8 = Math.Max(65536, width * 4);
		for (int m = 0; m < array7.Length; m += num8)
		{
			Chunk(memoryStream2, "IDAT", array7.AsSpan(m, Math.Min(num8, array7.Length - m)).ToArray());
		}
		Chunk(memoryStream2, "IEND", Array.Empty<byte>());
		return memoryStream2.ToArray();
	}

	private static int Paeth(int a, int b, int c)
	{
		int num = a + b - c;
		int num2 = Math.Abs(num - a);
		int num3 = Math.Abs(num - b);
		int num4 = Math.Abs(num - c);
		if (num2 > num3 || num2 > num4)
		{
			if (num3 > num4)
			{
				return c;
			}
			return b;
		}
		return a;
	}

	private static void Chunk(Stream s, string type, byte[] data)
	{
		Span<byte> span = stackalloc byte[4];
		BinaryPrimitives.WriteInt32BigEndian(span, data.Length);
		s.Write(span);
		byte[] array = new byte[4]
		{
			(byte)type[0],
			(byte)type[1],
			(byte)type[2],
			(byte)type[3]
		};
		s.Write(array);
		s.Write(data);
		uint crc = Crc32(array, uint.MaxValue);
		crc = Crc32(data, crc) ^ 0xFFFFFFFFu;
		BinaryPrimitives.WriteUInt32BigEndian(span, crc);
		s.Write(span);
	}

	private static uint[] MakeCrcTable()
	{
		uint[] array = new uint[256];
		for (uint num = 0u; num < 256; num++)
		{
			uint num2 = num;
			for (int i = 0; i < 8; i++)
			{
				num2 = (((num2 & 1) != 0) ? (0xEDB88320u ^ (num2 >> 1)) : (num2 >> 1));
			}
			array[num] = num2;
		}
		return array;
	}

	private static uint Crc32(byte[] data, uint crc)
	{
		foreach (byte b in data)
		{
			crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
		}
		return crc;
	}
}
