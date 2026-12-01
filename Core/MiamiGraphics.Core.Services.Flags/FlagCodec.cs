using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using ImageMagick;

namespace MiamiGraphics.Core.Services.Flags;

public static class FlagCodec
{
	private const int BlockBytes = 8;

	private static readonly float[] ToLinTable = BuildToLin();

	private static readonly uint[] CrcTable = BuildCrc();

	private static int Blocks(int n)
	{
		return Math.Max(1, (n + 3) / 4);
	}

	private static int Dim(int n, int level)
	{
		return Math.Max(1, n >> level);
	}

	private static int LevelLength(int w, int h, int level)
	{
		return Blocks(Dim(w, level)) * Blocks(Dim(h, level)) * 8;
	}

	public static int DataLength(int w, int h, int levels)
	{
		if (w <= 0 || h <= 0 || levels <= 0)
		{
			throw new FlagException("bad_input", $"размер листа {w}×{h} L{levels}");
		}
		int num = 0;
		for (int i = 0; i < levels; i++)
		{
			num += LevelLength(w, h, i);
		}
		return num;
	}

	internal static int LevelOffset(int w, int h, int level)
	{
		int num = 0;
		for (int i = 0; i < level; i++)
		{
			num += LevelLength(w, h, i);
		}
		return num;
	}

	public static int SleeveBlocks(int w)
	{
		return Math.Max(1, (w / 64 + 3) / 4);
	}

	public static int SleeveWidth(int w)
	{
		return Math.Max(1, w / 64);
	}

	private static float[] BuildToLin()
	{
		float[] array = new float[256];
		for (int i = 0; i < 256; i++)
		{
			double num = (double)i / 255.0;
			array[i] = (float)((num <= 0.04045) ? (num / 12.92) : Math.Pow((num + 0.055) / 1.055, 2.4));
		}
		return array;
	}

	public static float ToLinear(byte v)
	{
		return ToLinTable[v];
	}

	public static byte ToSrgb(float lin)
	{
		if (lin <= 0f)
		{
			return 0;
		}
		if (lin >= 1f)
		{
			return byte.MaxValue;
		}
		return (byte)Math.Clamp((int)Math.Round((((double)lin <= 0.0031308) ? ((double)lin * 12.92) : (1.055 * Math.Pow(lin, 5.0 / 12.0) - 0.055)) * 255.0, MidpointRounding.AwayFromZero), 0, 255);
	}

	internal static byte[] HalfLinear(byte[] rgba, int w, int h)
	{
		int num = Math.Max(1, w / 2);
		int num2 = Math.Max(1, h / 2);
		byte[] array = new byte[num * num2 * 4];
		for (int i = 0; i < num2; i++)
		{
			int num3 = Math.Min(h - 1, i * 2);
			int num4 = Math.Min(h - 1, i * 2 + 1);
			for (int j = 0; j < num; j++)
			{
				int num5 = Math.Min(w - 1, j * 2);
				int num6 = Math.Min(w - 1, j * 2 + 1);
				int num7 = (num3 * w + num5) * 4;
				int num8 = (num3 * w + num6) * 4;
				int num9 = (num4 * w + num5) * 4;
				int num10 = (num4 * w + num6) * 4;
				int num11 = (i * num + j) * 4;
				for (int k = 0; k < 3; k++)
				{
					array[num11 + k] = ToSrgb((ToLinTable[rgba[num7 + k]] + ToLinTable[rgba[num8 + k]] + ToLinTable[rgba[num9 + k]] + ToLinTable[rgba[num10 + k]]) * 0.25f);
				}
				array[num11 + 3] = byte.MaxValue;
			}
		}
		return array;
	}

	private static void Unpack565(ushort c, out int r, out int g, out int b)
	{
		int num = (c >> 11) & 0x1F;
		int num2 = (c >> 5) & 0x3F;
		int num3 = c & 0x1F;
		r = (num << 3) | (num >> 2);
		g = (num2 << 2) | (num2 >> 4);
		b = (num3 << 3) | (num3 >> 2);
	}

	private static void Palette(byte[] dxt, int at, Span<byte> pal)
	{
		ushort num = (ushort)(dxt[at] | (dxt[at + 1] << 8));
		ushort num2 = (ushort)(dxt[at + 2] | (dxt[at + 3] << 8));
		Unpack565(num, out var r, out var g, out var b);
		Unpack565(num2, out var r2, out var g2, out var b2);
		pal[0] = (byte)r;
		pal[1] = (byte)g;
		pal[2] = (byte)b;
		pal[3] = byte.MaxValue;
		pal[4] = (byte)r2;
		pal[5] = (byte)g2;
		pal[6] = (byte)b2;
		pal[7] = byte.MaxValue;
		if (num > num2)
		{
			pal[8] = (byte)((2 * r + r2 + 1) / 3);
			pal[9] = (byte)((2 * g + g2 + 1) / 3);
			pal[10] = (byte)((2 * b + b2 + 1) / 3);
			pal[12] = (byte)((r + 2 * r2 + 1) / 3);
			pal[13] = (byte)((g + 2 * g2 + 1) / 3);
			pal[14] = (byte)((b + 2 * b2 + 1) / 3);
		}
		else
		{
			pal[8] = (byte)((r + r2) / 2);
			pal[9] = (byte)((g + g2) / 2);
			pal[10] = (byte)((b + b2) / 2);
			pal[12] = 0;
			pal[13] = 0;
			pal[14] = 0;
		}
		pal[11] = byte.MaxValue;
		pal[15] = byte.MaxValue;
	}

	private static void DecodeLevel(byte[] dxt, int offset, int w, int h, byte[] dst)
	{
		int num = Blocks(w);
		int num2 = Blocks(h);
		Span<byte> pal = stackalloc byte[16];
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				int num3 = offset + (i * num + j) * 8;
				Palette(dxt, num3, pal);
				uint num4 = (uint)(dxt[num3 + 4] | (dxt[num3 + 5] << 8) | (dxt[num3 + 6] << 16) | (dxt[num3 + 7] << 24));
				for (int k = 0; k < 4; k++)
				{
					int num5 = i * 4 + k;
					if (num5 >= h)
					{
						break;
					}
					for (int l = 0; l < 4; l++)
					{
						int num6 = j * 4 + l;
						int num7 = (int)((num4 >> 2 * (k * 4 + l)) & 3);
						if (num6 < w)
						{
							int num8 = (num5 * w + num6) * 4;
							dst[num8] = pal[num7 * 4];
							dst[num8 + 1] = pal[num7 * 4 + 1];
							dst[num8 + 2] = pal[num7 * 4 + 2];
							dst[num8 + 3] = byte.MaxValue;
						}
					}
				}
			}
		}
	}

	public static byte[] Decode(byte[] dxt, int w, int h, int level)
	{
		if (level < 0)
		{
			throw new FlagException("bad_input", $"уровень {level}");
		}
		int num = Dim(w, level);
		int num2 = Dim(h, level);
		int num3 = LevelOffset(w, h, level);
		if (dxt == null || dxt.Length < num3 + LevelLength(w, h, level))
		{
			throw new FlagException("sheet_mismatch", $"данных листа {dxt?.Length ?? 0} байт, уровню {level} ({w}×{h}) мало");
		}
		byte[] array = new byte[num * num2 * 4];
		DecodeLevel(dxt, num3, num, num2, array);
		return array;
	}

	public static byte[] Encode(byte[] rgba, int w, int h, int levels, byte[]? vanillaDxt, out FlagEncodeStats stats)
	{
		if (rgba == null || rgba.Length != w * h * 4)
		{
			throw new FlagException("bad_input", $"пикселей {rgba?.Length ?? 0} байт, ждали {w * h * 4} ({w}×{h})");
		}
		int num = DataLength(w, h, levels);
		if (vanillaDxt != null && vanillaDxt.Length != num)
		{
			throw new FlagException("sheet_mismatch", $"ваниль {vanillaDxt.Length} байт, лист {w}×{h} L{levels} - {num}");
		}
		byte[] array = new byte[num];
		int totalBlocks = num / 8;
		byte[][] src = new byte[levels][];
		bool[][] changed = new bool[levels][];
		byte[][] array2 = new byte[levels][];
		src[0] = (byte[])rgba.Clone();
		for (int i = 3; i < src[0].Length; i += 4)
		{
			src[0][i] = byte.MaxValue;
		}
		changed[0] = new bool[w * h];
		if (vanillaDxt != null)
		{
			array2[0] = Decode(vanillaDxt, w, h, 0);
			int num2 = Math.Min(w, SleeveWidth(w));
			for (int j = 0; j < h; j++)
			{
				Buffer.BlockCopy(array2[0], j * w * 4, src[0], j * w * 4, num2 * 4);
			}
			for (int k = 0; k < w * h; k++)
			{
				int num3 = k * 4;
				changed[0][k] = src[0][num3] != array2[0][num3] || src[0][num3 + 1] != array2[0][num3 + 1] || src[0][num3 + 2] != array2[0][num3 + 2];
			}
		}
		else
		{
			Array.Fill(changed[0], value: true);
		}
		for (int l = 1; l < levels; l++)
		{
			int num4 = Dim(w, l - 1);
			int num5 = Dim(h, l - 1);
			int num6 = Dim(w, l);
			int num7 = Dim(h, l);
			byte[] array3 = HalfLinear(src[l - 1], num4, num5);
			bool[] array4 = new bool[num6 * num7];
			bool[] array5 = changed[l - 1];
			for (int m = 0; m < num7; m++)
			{
				for (int n = 0; n < num6; n++)
				{
					int num8 = Math.Min(num4 - 1, n * 2);
					int num9 = Math.Min(num4 - 1, n * 2 + 1);
					int num10 = Math.Min(num5 - 1, m * 2);
					int num11 = Math.Min(num5 - 1, m * 2 + 1);
					array4[m * num6 + n] = array5[num10 * num4 + num8] || array5[num10 * num4 + num9] || array5[num11 * num4 + num8] || array5[num11 * num4 + num9];
				}
			}
			if (vanillaDxt != null)
			{
				array2[l] = Decode(vanillaDxt, w, h, l);
				for (int num12 = 0; num12 < num6 * num7; num12++)
				{
					if (!array4[num12])
					{
						int num13 = num12 * 4;
						array3[num13] = array2[l][num13];
						array3[num13 + 1] = array2[l][num13 + 1];
						array3[num13 + 2] = array2[l][num13 + 2];
					}
				}
			}
			src[l] = array3;
			changed[l] = array4;
		}
		byte[][] encoded = new byte[levels][];
		Parallel.For(0, levels, (int num29) =>
		{
			int w2 = Dim(w, num29);
			int h2 = Dim(h, num29);
			bool flag2 = false;
			bool[] array7 = changed[num29];
			for (int num30 = 0; num30 < array7.Length; num30++)
			{
				if (array7[num30])
				{
					flag2 = true;
					break;
				}
			}
			encoded[num29] = (flag2 ? EncodeLevel(src[num29], w2, h2) : Array.Empty<byte>());
		});
		int num14 = 0;
		for (int num15 = 0; num15 < levels; num15++)
		{
			int num16 = Dim(w, num15);
			int num17 = Dim(h, num15);
			int num18 = Blocks(num16);
			int num19 = Blocks(num17);
			int num20 = LevelOffset(w, h, num15);
			bool[] array6 = changed[num15];
			for (int num21 = 0; num21 < num19; num21++)
			{
				for (int num22 = 0; num22 < num18; num22++)
				{
					bool flag = false;
					for (int num23 = 0; num23 < 4; num23++)
					{
						if (flag)
						{
							break;
						}
						int num24 = num21 * 4 + num23;
						if (num24 >= num17)
						{
							break;
						}
						for (int num25 = 0; num25 < 4; num25++)
						{
							int num26 = num22 * 4 + num25;
							if (num26 < num16 && array6[num24 * num16 + num26])
							{
								flag = true;
								break;
							}
						}
					}
					int num27 = num21 * num18 + num22;
					int num28 = num20 + num27 * 8;
					if (flag)
					{
						Buffer.BlockCopy(encoded[num15], num27 * 8, array, num28, 8);
						num14++;
					}
					else
					{
						Buffer.BlockCopy(vanillaDxt, num28, array, num28, 8);
					}
				}
			}
		}
		stats = new FlagEncodeStats(num14, totalBlocks, Psnr(src[0], Decode(array, w, h, 0)));
		return array;
	}

	private static byte[] EncodeLevel(byte[] rgba, int w, int h)
	{
		int num = Blocks(w) * Blocks(h) * 8;
		int num2 = Blocks(w) * 4;
		int num3 = Blocks(h) * 4;
		byte[] array = rgba;
		if (num2 != w || num3 != h)
		{
			array = new byte[num2 * num3 * 4];
			for (int i = 0; i < num3; i++)
			{
				for (int j = 0; j < num2; j++)
				{
					Buffer.BlockCopy(rgba, (Math.Min(h - 1, i) * w + Math.Min(w - 1, j)) * 4, array, (i * num2 + j) * 4, 4);
				}
			}
		}
		using MagickImage magickImage = new MagickImage();
		magickImage.ReadPixels(array, new PixelReadSettings((uint)num2, (uint)num3, StorageType.Char, PixelMapping.RGBA));
		magickImage.Settings.SetDefine(MagickFormat.Dds, "compression", "dxt1");
		magickImage.Settings.SetDefine(MagickFormat.Dds, "mipmaps", "0");
		magickImage.Settings.SetDefine(MagickFormat.Dds, "cluster-fit", "true");
		magickImage.Alpha(AlphaOption.Off);
		magickImage.Format = MagickFormat.Dds;
		byte[] array2 = magickImage.ToByteArray();
		if (array2.Length < 128 + num)
		{
			throw new FlagException("error", $"DDS уровня {w}×{h}: {array2.Length} байт");
		}
		return array2.AsSpan(128, num).ToArray();
	}

	internal static double? Psnr(byte[] a, byte[] b)
	{
		double num = 0.0;
		long num2 = 0L;
		for (int i = 0; i + 3 < a.Length && i + 3 < b.Length; i += 4)
		{
			for (int j = 0; j < 3; j++)
			{
				double num3 = a[i + j] - b[i + j];
				num += num3 * num3;
				num2++;
			}
		}
		if (num2 == 0L || num == 0.0)
		{
			return null;
		}
		return Math.Round(10.0 * Math.Log10(65025.0 / (num / (double)num2)), 2);
	}

	public static byte[] CopyWithSleeve(byte[] srcDxt, byte[] targetDxt, int w, int h, int levels)
	{
		int num = DataLength(w, h, levels);
		if (srcDxt == null || srcDxt.Length != num)
		{
			throw new FlagException("sheet_mismatch", $"источник {srcDxt?.Length ?? 0} байт, лист {w}×{h} L{levels} - {num}");
		}
		if (targetDxt == null || targetDxt.Length != num)
		{
			throw new FlagException("sheet_mismatch", $"лист вида {targetDxt?.Length ?? 0} байт, ждали {num}");
		}
		byte[] array = (byte[])srcDxt.Clone();
		int num2 = Blocks(w);
		int num3 = Blocks(h);
		int num4 = Math.Min(num2, SleeveBlocks(w));
		for (int i = 0; i < num3; i++)
		{
			Buffer.BlockCopy(targetDxt, i * num2 * 8, array, i * num2 * 8, num4 * 8);
		}
		return array;
	}

	public static byte[] ToDds(byte[] dxt, int w, int h, int levels)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using (BinaryWriter binaryWriter = new BinaryWriter(memoryStream, Encoding.ASCII, leaveOpen: true))
		{
			binaryWriter.Write(542327876u);
			binaryWriter.Write(124u);
			binaryWriter.Write(659463u);
			binaryWriter.Write((uint)h);
			binaryWriter.Write((uint)w);
			binaryWriter.Write((uint)LevelLength(w, h, 0));
			binaryWriter.Write(0u);
			binaryWriter.Write((uint)levels);
			for (int i = 0; i < 11; i++)
			{
				binaryWriter.Write(0u);
			}
			binaryWriter.Write(32u);
			binaryWriter.Write(4u);
			binaryWriter.Write(827611204u);
			for (int j = 0; j < 5; j++)
			{
				binaryWriter.Write(0u);
			}
			binaryWriter.Write(4198408u);
			binaryWriter.Write(0u);
			binaryWriter.Write(0u);
			binaryWriter.Write(0u);
			binaryWriter.Write(0u);
			binaryWriter.Write(dxt);
		}
		return memoryStream.ToArray();
	}

	public static byte[] ToPng(byte[] rgba, int w, int h)
	{
		if (rgba == null || rgba.Length != w * h * 4)
		{
			throw new FlagException("bad_input", $"PNG {w}×{h}: пикселей {rgba?.Length ?? 0} байт");
		}
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(new byte[8] { 137, 80, 78, 71, 13, 10, 26, 10 });
		byte[] array = new byte[13];
		WriteBe(array, 0, (uint)w);
		WriteBe(array, 4, (uint)h);
		array[8] = 8;
		array[9] = 6;
		Chunk(memoryStream, "IHDR", array);
		byte[] array2 = new byte[(w * 4 + 1) * h];
		for (int i = 0; i < h; i++)
		{
			int num = i * (w * 4 + 1);
			array2[num] = 1;
			for (int j = 0; j < w * 4; j++)
			{
				byte b = rgba[i * w * 4 + j];
				byte b2 = (byte)((j >= 4) ? rgba[i * w * 4 + j - 4] : 0);
				array2[num + 1 + j] = (byte)(b - b2);
			}
		}
		using (MemoryStream memoryStream2 = new MemoryStream())
		{
			using (ZLibStream zLibStream = new ZLibStream(memoryStream2, CompressionLevel.Optimal, leaveOpen: true))
			{
				zLibStream.Write(array2);
			}
			Chunk(memoryStream, "IDAT", memoryStream2.ToArray());
		}
		Chunk(memoryStream, "IEND", Array.Empty<byte>());
		return memoryStream.ToArray();
	}

	public static byte[] GrayToPng(byte[] gray, int w, int h)
	{
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(new byte[8] { 137, 80, 78, 71, 13, 10, 26, 10 });
		byte[] array = new byte[13];
		WriteBe(array, 0, (uint)w);
		WriteBe(array, 4, (uint)h);
		array[8] = 8;
		array[9] = 0;
		Chunk(memoryStream, "IHDR", array);
		byte[] array2 = new byte[(w + 1) * h];
		for (int i = 0; i < h; i++)
		{
			array2[i * (w + 1)] = 0;
			Buffer.BlockCopy(gray, i * w, array2, i * (w + 1) + 1, w);
		}
		using (MemoryStream memoryStream2 = new MemoryStream())
		{
			using (ZLibStream zLibStream = new ZLibStream(memoryStream2, CompressionLevel.Optimal, leaveOpen: true))
			{
				zLibStream.Write(array2);
			}
			Chunk(memoryStream, "IDAT", memoryStream2.ToArray());
		}
		Chunk(memoryStream, "IEND", Array.Empty<byte>());
		return memoryStream.ToArray();
	}

	public static (byte[] Rgba, int W, int H) FromPng(byte[] png)
	{
		if (png == null || png.Length < 8)
		{
			throw new FlagException("bad_input", "пустая картинка");
		}
		try
		{
			using MagickImage magickImage = new MagickImage(png);
			magickImage.ColorSpace = ColorSpace.sRGB;
			if (!magickImage.HasAlpha)
			{
				magickImage.Alpha(AlphaOption.Opaque);
			}
			using IPixelCollection<ushort> pixelCollection = magickImage.GetPixels();
			return (Rgba: pixelCollection.ToByteArray(PixelMapping.RGBA) ?? throw new InvalidDataException("пиксели не прочитаны"), W: (int)magickImage.Width, H: (int)magickImage.Height);
		}
		catch (FlagException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			throw new FlagException("bad_input", "картинка не читается: " + ex2.Message);
		}
	}

	private static void WriteBe(byte[] b, int at, uint v)
	{
		b[at] = (byte)(v >> 24);
		b[at + 1] = (byte)(v >> 16);
		b[at + 2] = (byte)(v >> 8);
		b[at + 3] = (byte)v;
	}

	private static void Chunk(Stream s, string type, byte[] data)
	{
		byte[] array = new byte[4];
		WriteBe(array, 0, (uint)data.Length);
		s.Write(array);
		byte[] array2 = new byte[4 + data.Length];
		Encoding.ASCII.GetBytes(type).CopyTo(array2, 0);
		data.CopyTo(array2, 4);
		s.Write(array2);
		byte[] array3 = new byte[4];
		WriteBe(array3, 0, Crc32(array2));
		s.Write(array3);
	}

	private static uint[] BuildCrc()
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

	private static uint Crc32(byte[] data)
	{
		uint num = uint.MaxValue;
		foreach (byte b in data)
		{
			num = CrcTable[(num ^ b) & 0xFF] ^ (num >> 8);
		}
		return ~num;
	}
}
