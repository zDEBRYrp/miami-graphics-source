using System;
using System.Text;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxDdsGrey
{
	public static byte[]? Grey(byte[] dds, bool byValue = false)
	{
		if (dds.Length < 128 || dds[0] != 68 || dds[1] != 68 || dds[2] != 83 || dds[3] != 32)
		{
			return null;
		}
		int num = BitConverter.ToInt32(dds, 12);
		int num2 = BitConverter.ToInt32(dds, 16);
		int num3 = Math.Max(1, BitConverter.ToInt32(dds, 28));
		string text = Encoding.ASCII.GetString(dds, 84, 4);
		bool dxt = false;
		int num4;
		int num5;
		switch (text)
		{
		case "DXT1":
			num4 = 8;
			num5 = 0;
			dxt = true;
			break;
		case "DXT3":
		case "DXT5":
			num4 = 16;
			num5 = 8;
			break;
		default:
			return null;
		}
		byte[] array = (byte[])dds.Clone();
		int num6 = 128;
		for (int i = 0; i < num3; i++)
		{
			int num7 = Math.Max(1, num2 >> i);
			int num8 = Math.Max(1, num >> i);
			int num9 = Math.Max(1, (num7 + 3) / 4) * Math.Max(1, (num8 + 3) / 4);
			for (int j = 0; j < num9; j++)
			{
				int num10 = num6 + j * num4 + num5;
				if (num10 + 8 > array.Length)
				{
					return array;
				}
				GreyBlock(array, num10, dxt, byValue);
			}
			num6 += num9 * num4;
			if (num6 >= array.Length)
			{
				break;
			}
		}
		return array;
	}

	private static ushort ToGrey(ushort c, bool byValue)
	{
		double num = (double)((c >> 11) & 0x1F) * 255.0 / 31.0;
		double num2 = (double)((c >> 5) & 0x3F) * 255.0 / 63.0;
		double num3 = (double)(c & 0x1F) * 255.0 / 31.0;
		double num4 = (byValue ? Math.Max(num, Math.Max(num2, num3)) : (0.2126 * num + 0.7152 * num2 + 0.0722 * num3));
		int value = (int)Math.Round(num4 * 31.0 / 255.0);
		int value2 = (int)Math.Round(num4 * 63.0 / 255.0);
		value = Math.Clamp(value, 0, 31);
		value2 = Math.Clamp(value2, 0, 63);
		return (ushort)((value << 11) | (value2 << 5) | value);
	}

	private static void GreyBlock(byte[] d, int o, bool dxt1, bool byValue)
	{
		ushort num = (ushort)(d[o] | (d[o + 1] << 8));
		ushort num2 = (ushort)(d[o + 2] | (d[o + 3] << 8));
		ushort num3 = ToGrey(num, byValue);
		ushort num4 = ToGrey(num2, byValue);
		uint num5 = BitConverter.ToUInt32(d, o + 4);
		if (dxt1)
		{
			if (num > num2)
			{
				if (num3 == num4)
				{
					if ((num3 & 0x7E0) != 2016)
					{
						num3 += 32;
					}
					else
					{
						num4 -= 32;
					}
				}
				if (num3 < num4)
				{
					ushort num6 = num4;
					num4 = num3;
					num3 = num6;
					num5 ^= 0x55555555;
				}
			}
			else if (num3 > num4)
			{
				ushort num7 = num4;
				num4 = num3;
				num3 = num7;
				uint num8 = 0u;
				for (int i = 0; i < 16; i++)
				{
					uint num9 = (num5 >> 2 * i) & 3;
					if (num9 < 2)
					{
						num9 ^= 1;
					}
					num8 |= num9 << 2 * i;
				}
				num5 = num8;
			}
		}
		d[o] = (byte)num3;
		d[o + 1] = (byte)(num3 >> 8);
		d[o + 2] = (byte)num4;
		d[o + 3] = (byte)(num4 >> 8);
		BitConverter.GetBytes(num5).CopyTo(d, o + 4);
	}
}
