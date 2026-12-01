using System;
using System.Collections.Generic;
using System.Text;

namespace MiamiGraphics.Core.Services.GameFonts;

public sealed record TtfInfo(string Family, bool IsCff, int Glyphs, int Latin, int Cyrillic, int Digits)
{
	public bool HasCyrillic => Cyrillic >= 64;

	public bool HasLatin => Latin >= 50;

	public bool HasDigits => Digits == 10;

	public int FsType { get; init; }

	public bool RestrictedLicense
	{
		get
		{
			if ((FsType & 2) != 0)
			{
				return (FsType & 0xC) == 0;
			}
			return false;
		}
	}

	public const int CyrillicTotal = 66;

	public const int MaxCmapGroups = 65536;

	private const string CyrillicLetters = "АБВГДЕЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдежзийклмнопрстуфхцчшщъыьэюяЁё";

	private static readonly int[] Wanted = BuildWanted();

	private static int[] BuildWanted()
	{
		SortedSet<int> sortedSet = new SortedSet<int>();
		for (int i = 48; i <= 57; i++)
		{
			sortedSet.Add(i);
		}
		for (int j = 65; j <= 90; j++)
		{
			sortedSet.Add(j);
		}
		for (int k = 97; k <= 122; k++)
		{
			sortedSet.Add(k);
		}
		string text = "АБВГДЕЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдежзийклмнопрстуфхцчшщъыьэюяЁё";
		foreach (char item in text)
		{
			sortedSet.Add(item);
		}
		int[] array = new int[sortedSet.Count];
		sortedSet.CopyTo(array);
		return array;
	}

	public static TtfInfo? TryRead(byte[] data)
	{
		try
		{
			return Read(data);
		}
		catch
		{
			return null;
		}
	}

	public static TtfInfo Read(byte[] d)
	{
		int num = 0;
		uint num2 = U32(d, 0);
		if (num2 == 1953784678)
		{
			uint num3 = U32(d, 12);
			Need(d, num3, (long)num3 + 12L, "шрифт коллекции");
			num = (int)num3;
		}
		num2 = U32(d, num);
		bool flag = num2 == 1330926671;
		if (!flag && num2 != 65536 && num2 != 1953658213)
		{
			throw new FormatException("не TTF/OTF");
		}
		int num4 = U16(d, num + 4);
		Need(d, num, (long)num + 12L + (long)num4 * 16L, "каталог таблиц");
		Dictionary<string, (int, int)> dictionary = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
		for (int i = 0; i < num4; i++)
		{
			int num5 = num + 12 + i * 16;
			dictionary[Encoding.ASCII.GetString(d, num5, 4)] = ((int)U32(d, num5 + 8), (int)U32(d, num5 + 12));
		}
		if (!dictionary.TryGetValue("cmap", out var value))
		{
			throw new FormatException("нет cmap");
		}
		bool[] array = ReadCmap(d, value.Item1);
		int glyphs = (dictionary.TryGetValue("maxp", out var value2) ? U16(d, value2.Item1 + 4) : 0);
		string family = (dictionary.TryGetValue("name", out var value3) ? ReadName(d, value3.Item1) : "");
		int fsType = ((dictionary.TryGetValue("OS/2", out var value4) && value4.Item2 >= 10 && value4.Item1 >= 0 && value4.Item1 + 10 <= d.Length) ? U16(d, value4.Item1 + 8) : 0);
		int num6 = 0;
		int num7 = 0;
		int num8 = 0;
		for (int j = 0; j < Wanted.Length; j++)
		{
			if (!array[j])
			{
				continue;
			}
			int num9 = Wanted[j];
			if (num9 >= 48 && num9 <= 57)
			{
				num8++;
				continue;
			}
			bool flag2;
			switch (num9)
			{
			case 65:
			case 66:
			case 67:
			case 68:
			case 69:
			case 70:
			case 71:
			case 72:
			case 73:
			case 74:
			case 75:
			case 76:
			case 77:
			case 78:
			case 79:
			case 80:
			case 81:
			case 82:
			case 83:
			case 84:
			case 85:
			case 86:
			case 87:
			case 88:
			case 89:
			case 90:
			case 97:
			case 98:
			case 99:
			case 100:
			case 101:
			case 102:
			case 103:
			case 104:
			case 105:
			case 106:
			case 107:
			case 108:
			case 109:
			case 110:
			case 111:
			case 112:
			case 113:
			case 114:
			case 115:
			case 116:
			case 117:
			case 118:
			case 119:
			case 120:
			case 121:
			case 122:
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			if (flag2)
			{
				num6++;
			}
			else
			{
				num7++;
			}
		}
		return new TtfInfo(family, flag, glyphs, num6, num7, num8)
		{
			FsType = fsType
		};
	}

	private static bool[] ReadCmap(byte[] d, int at)
	{
		Need(d, at, (long)at + 4L, "cmap");
		int num = U16(d, at + 2);
		Need(d, at, (long)at + 4L + (long)num * 8L, "записи cmap");
		int num2 = -1;
		int num3 = -1;
		int num4 = 0;
		while (num4 < num)
		{
			int num5 = at + 4 + num4 * 8;
			int num6 = U16(d, num5);
			int num7 = U16(d, num5 + 2);
			long num8 = at + U32(d, num5 + 4);
			Need(d, num8, num8 + 2, "таблица cmap");
			int num9 = U16(d, (int)num8);
			int num10;
			if (num6 != 0)
			{
				if (num6 != 3)
				{
					goto IL_00d1;
				}
				if (num7 != 1)
				{
					if (num7 != 10 || num9 != 12)
					{
						goto IL_00d1;
					}
					num10 = 4;
				}
				else
				{
					if (num9 != 4)
					{
						goto IL_00d1;
					}
					num10 = 2;
				}
			}
			else if (num9 != 4)
			{
				if (num9 != 12)
				{
					goto IL_00d1;
				}
				num10 = 3;
			}
			else
			{
				num10 = 1;
			}
			goto IL_00d4;
			IL_00d4:
			int num11 = num10;
			if (num11 > num3)
			{
				num3 = num11;
				num2 = (int)num8;
			}
			num4++;
			continue;
			IL_00d1:
			num10 = -1;
			goto IL_00d4;
		}
		bool[] array = new bool[Wanted.Length];
		if (num2 < 0)
		{
			return array;
		}
		switch (U16(d, num2))
		{
		case 4:
			Format4(d, num2, array);
			break;
		case 12:
			Format12(d, num2, array);
			break;
		}
		return array;
	}

	private static void Format4(byte[] d, int t, bool[] has)
	{
		Need(d, t, (long)t + 8L, "cmap 4");
		int num = U16(d, t + 6);
		int num2 = num / 2;
		int num3 = t + 14;
		int num4 = num3 + num + 2;
		int num5 = num4 + num;
		int num6 = num5 + num;
		if (num2 > 0)
		{
			Need(d, t, num6 + (long)num2 * 2L, "сегменты cmap 4");
		}
		int num7 = Wanted[0];
		int num8 = Wanted[^1];
		int num9 = Wanted.Length;
		for (int i = 0; i < num2; i++)
		{
			if (num9 <= 0)
			{
				break;
			}
			int num10 = U16(d, num3 + i * 2);
			int num11 = U16(d, num4 + i * 2);
			if (num11 > num10 || num10 < num7 || num11 > num8)
			{
				continue;
			}
			short num12 = (short)U16(d, num5 + i * 2);
			int num13 = U16(d, num6 + i * 2);
			for (int j = FirstWanted(num11); j < Wanted.Length && Wanted[j] <= num10; j++)
			{
				if (has[j])
				{
					continue;
				}
				int num14 = Wanted[j];
				int num15;
				if (num13 == 0)
				{
					num15 = (num14 + num12) & 0xFFFF;
				}
				else
				{
					int num16 = num6 + i * 2 + num13 + (num14 - num11) * 2;
					num15 = ((num16 + 1 < d.Length) ? U16(d, num16) : 0);
					if (num15 != 0)
					{
						num15 = (num15 + num12) & 0xFFFF;
					}
				}
				if (num15 != 0)
				{
					has[j] = true;
					num9--;
				}
			}
		}
	}

	private static void Format12(byte[] d, int t, bool[] has)
	{
		Need(d, t, (long)t + 16L, "cmap 12");
		long num = U32(d, t + 12);
		if (num > 0)
		{
			Need(d, t, (long)t + 16L + num * 12, "группы cmap 12");
		}
		int num2 = (int)Math.Min(num, 65536L);
		int num3 = Wanted[0];
		int num4 = Wanted[^1];
		int num5 = Wanted.Length;
		for (int i = 0; i < num2; i++)
		{
			if (num5 <= 0)
			{
				break;
			}
			int num6 = t + 16 + i * 12;
			uint num7 = U32(d, num6);
			uint num8 = U32(d, num6 + 4);
			uint num9 = U32(d, num6 + 8);
			if (num7 > num8 || num8 < num3 || num7 > num4)
			{
				continue;
			}
			for (int j = FirstWanted((int)num7); j < Wanted.Length && Wanted[j] <= num8; j++)
			{
				if (!has[j] && (int)num9 + (Wanted[j] - (int)num7) != 0)
				{
					has[j] = true;
					num5--;
				}
			}
		}
	}

	private static string ReadName(byte[] d, int at)
	{
		Need(d, at, (long)at + 6L, "name");
		int num = U16(d, at + 2);
		int num2 = at + U16(d, at + 4);
		Need(d, at, (long)at + 6L + (long)num * 12L, "записи name");
		int num3 = -1;
		int count = 0;
		int num4 = -1;
		int count2 = 0;
		for (int i = 0; i < num; i++)
		{
			int num5 = at + 6 + i * 12;
			int num6 = U16(d, num5);
			int num7 = U16(d, num5 + 6);
			int num8 = U16(d, num5 + 8);
			int num9 = num2 + U16(d, num5 + 10);
			if ((num7 != 1 && num7 != 4) || num9 + num8 > d.Length)
			{
				continue;
			}
			switch (num6)
			{
			case 0:
			case 3:
				if (num3 < 0 || num7 == 1)
				{
					num3 = num9;
					count = num8;
				}
				break;
			case 1:
				if (num4 < 0)
				{
					num4 = num9;
					count2 = num8;
				}
				break;
			}
		}
		string text;
		if (num3 >= 0)
		{
			text = Encoding.BigEndianUnicode.GetString(d, num3, count);
		}
		else
		{
			text = ((num4 >= 0) ? Encoding.Latin1.GetString(d, num4, count2) : "");
		}
		return text.Trim();
	}

	private static int FirstWanted(int x)
	{
		int num = Array.BinarySearch(Wanted, x);
		if (num < 0)
		{
			return ~num;
		}
		return num;
	}

	private static void Need(byte[] d, long start, long end, string what)
	{
		if (start < 0 || end > d.Length)
		{
			throw new FormatException(what + " за концом файла");
		}
	}

	private static int U16(byte[] d, int o)
	{
		return (d[o] << 8) | d[o + 1];
	}

	private static uint U32(byte[] d, int o)
	{
		return (uint)((d[o] << 24) | (d[o + 1] << 16) | (d[o + 2] << 8) | d[o + 3]);
	}
}
