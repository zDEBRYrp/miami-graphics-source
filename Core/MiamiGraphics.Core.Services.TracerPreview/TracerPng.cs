using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace MiamiGraphics.Core.Services.TracerPreview;

public static class TracerPng
{
	private static readonly byte[] Sig = new byte[8] { 137, 80, 78, 71, 13, 10, 26, 10 };

	private static readonly uint[] CrcTable = MakeCrc();

	private static uint[] MakeCrc()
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

	private static uint Crc(byte[] type, byte[] data)
	{
		uint num = uint.MaxValue;
		byte[] array = type;
		foreach (byte b in array)
		{
			num = CrcTable[(num ^ b) & 0xFF] ^ (num >> 8);
		}
		array = data;
		foreach (byte b2 in array)
		{
			num = CrcTable[(num ^ b2) & 0xFF] ^ (num >> 8);
		}
		return num ^ 0xFFFFFFFFu;
	}

	private static void Chunk(Stream s, string type, byte[] data)
	{
		byte[] bytes = Encoding.ASCII.GetBytes(type);
		WriteBE(s, (uint)data.Length);
		s.Write(bytes);
		s.Write(data);
		WriteBE(s, Crc(bytes, data));
	}

	private static void WriteBE(Stream s, uint v)
	{
		s.WriteByte((byte)(v >> 24));
		s.WriteByte((byte)(v >> 16));
		s.WriteByte((byte)(v >> 8));
		s.WriteByte((byte)v);
	}

	private static uint ReadBE(byte[] b, int o)
	{
		return (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]);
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

	public static byte[] Encode(byte[] bgra, int w, int h)
	{
		int num = w * 4;
		byte[] array = new byte[h * (num + 1)];
		byte[] array2 = new byte[num];
		byte[] array3 = new byte[num];
		byte[][] array4 = new byte[5][];
		for (int i = 0; i < 5; i++)
		{
			array4[i] = new byte[num];
		}
		for (int j = 0; j < h; j++)
		{
			for (int k = 0; k < num; k += 4)
			{
				int num2 = j * num + k;
				array3[k] = bgra[num2 + 2];
				array3[k + 1] = bgra[num2 + 1];
				array3[k + 2] = bgra[num2];
				array3[k + 3] = bgra[num2 + 3];
			}
			int num3 = 0;
			long num4 = long.MaxValue;
			for (int l = 0; l < 5; l++)
			{
				byte[] array5 = array4[l];
				long num5 = 0L;
				for (int m = 0; m < num; m++)
				{
					int num6 = ((m >= 4) ? array3[m - 4] : 0);
					int num7 = array2[m];
					int c = ((m >= 4) ? array2[m - 4] : 0);
					array5[m] = (byte)(l switch
					{
						0 => array3[m], 
						1 => (uint)(array3[m] - num6), 
						2 => (uint)(array3[m] - num7), 
						3 => (uint)(array3[m] - (num6 + num7 >> 1)), 
						_ => (uint)(array3[m] - Paeth(num6, num7, c)), 
					});
					int num8 = array5[m];
					num5 += ((num8 < 128) ? num8 : (256 - num8));
				}
				if (num5 < num4)
				{
					num4 = num5;
					num3 = l;
				}
			}
			int num9 = j * (num + 1);
			array[num9] = (byte)num3;
			Buffer.BlockCopy(array4[num3], 0, array, num9 + 1, num);
			byte[] array6 = array3;
			array3 = array2;
			array2 = array6;
		}
		byte[] data;
		using (MemoryStream memoryStream = new MemoryStream())
		{
			using (ZLibStream zLibStream = new ZLibStream(memoryStream, CompressionLevel.SmallestSize, leaveOpen: true))
			{
				zLibStream.Write(array);
			}
			data = memoryStream.ToArray();
		}
		byte[] data2 = new byte[13]
		{
			(byte)(w >> 24),
			(byte)(w >> 16),
			(byte)(w >> 8),
			(byte)w,
			(byte)(h >> 24),
			(byte)(h >> 16),
			(byte)(h >> 8),
			(byte)h,
			8,
			6,
			0,
			0,
			0
		};
		using MemoryStream memoryStream2 = new MemoryStream();
		memoryStream2.Write(Sig);
		Chunk(memoryStream2, "IHDR", data2);
		Chunk(memoryStream2, "IDAT", data);
		Chunk(memoryStream2, "IEND", Array.Empty<byte>());
		return memoryStream2.ToArray();
	}

	public static (byte[] Bgra, int W, int H) Decode(byte[] png)
	{
		if (png.Length < 8 || !png.AsSpan(0, 8).SequenceEqual(Sig))
		{
			throw new InvalidDataException("не PNG");
		}
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		byte[] array = null;
		byte[] array2 = null;
		using MemoryStream memoryStream = new MemoryStream();
		int num6 = 8;
		while (num6 + 8 <= png.Length)
		{
			int num7 = (int)ReadBE(png, num6);
			string text = Encoding.ASCII.GetString(png, num6 + 4, 4);
			int num8 = num6 + 8;
			switch (text)
			{
			case "IHDR":
				num = (int)ReadBE(png, num8);
				num2 = (int)ReadBE(png, num8 + 4);
				num3 = png[num8 + 8];
				num4 = png[num8 + 9];
				num5 = png[num8 + 12];
				break;
			case "PLTE":
				array = png.AsSpan(num8, num7).ToArray();
				break;
			case "tRNS":
				array2 = png.AsSpan(num8, num7).ToArray();
				break;
			case "IDAT":
				memoryStream.Write(png, num8, num7);
				break;
			}
			if (text == "IEND")
			{
				break;
			}
			num6 = num8 + num7 + 4;
		}
		if (num3 != 8 || num5 != 0)
		{
			throw new InvalidDataException($"PNG: глубина {num3}, чересстрочность {num5} не поддержаны");
		}
		int num9 = num4 switch
		{
			0 => 1, 
			2 => 3, 
			3 => 1, 
			4 => 2, 
			6 => 4, 
			_ => throw new InvalidDataException("PNG: тип цвета " + num4), 
		};
		int num10 = num * num9;
		memoryStream.Position = 0L;
		byte[] array3;
		using (ZLibStream zLibStream = new ZLibStream(memoryStream, CompressionMode.Decompress))
		{
			using MemoryStream memoryStream2 = new MemoryStream();
			zLibStream.CopyTo(memoryStream2);
			array3 = memoryStream2.ToArray();
		}
		byte[] array4 = new byte[num10];
		byte[] array5 = new byte[num10];
		byte[] array6 = new byte[num * num2 * 4];
		for (int i = 0; i < num2; i++)
		{
			int num11 = i * (num10 + 1);
			int num12 = array3[num11];
			for (int j = 0; j < num10; j++)
			{
				int num13 = array3[num11 + 1 + j];
				int num14 = ((j >= num9) ? array5[j - num9] : 0);
				int num15 = array4[j];
				int c = ((j >= num9) ? array4[j - num9] : 0);
				byte[] array7 = array5;
				int num16 = j;
				array7[num16] = (byte)(num12 switch
				{
					0 => (uint)num13, 
					1 => (uint)(num13 + num14), 
					2 => (uint)(num13 + num15), 
					3 => (uint)(num13 + (num14 + num15 >> 1)), 
					4 => (uint)(num13 + Paeth(num14, num15, c)), 
					_ => throw new InvalidDataException("PNG: фильтр " + num12), 
				});
			}
			for (int k = 0; k < num; k++)
			{
				int num17 = (i * num + k) * 4;
				int num18 = k * num9;
				byte b = byte.MaxValue;
				byte b2;
				byte b3;
				byte b4;
				switch (num4)
				{
				case 0:
					b2 = (b3 = (b4 = array5[num18]));
					break;
				case 2:
					b2 = array5[num18];
					b3 = array5[num18 + 1];
					b4 = array5[num18 + 2];
					break;
				case 3:
				{
					int num19 = array5[num18];
					b2 = array[num19 * 3];
					b3 = array[num19 * 3 + 1];
					b4 = array[num19 * 3 + 2];
					if (array2 != null && num19 < array2.Length)
					{
						b = array2[num19];
					}
					break;
				}
				case 4:
					b2 = (b3 = (b4 = array5[num18]));
					b = array5[num18 + 1];
					break;
				default:
					b2 = array5[num18];
					b3 = array5[num18 + 1];
					b4 = array5[num18 + 2];
					b = array5[num18 + 3];
					break;
				}
				array6[num17] = b4;
				array6[num17 + 1] = b3;
				array6[num17 + 2] = b2;
				array6[num17 + 3] = b;
			}
			byte[] array8 = array5;
			array5 = array4;
			array4 = array8;
		}
		return (Bgra: array6, W: num, H: num2);
	}
}
