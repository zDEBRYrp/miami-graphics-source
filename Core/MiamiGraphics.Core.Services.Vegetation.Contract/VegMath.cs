using System;
using System.Text;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

internal static class VegMath
{
	public static double Round(double x)
	{
		if (double.IsNaN(x) || double.IsInfinity(x))
		{
			return x;
		}
		double num = Math.Ceiling(x);
		if (num - 0.5 > x)
		{
			num--;
		}
		return num;
	}

	public static double Hypot(double a, double b)
	{
		if (double.IsInfinity(a) || double.IsInfinity(b))
		{
			return double.PositiveInfinity;
		}
		if (double.IsNaN(a) || double.IsNaN(b))
		{
			return double.NaN;
		}
		double num = Math.Abs(a);
		double num2 = Math.Abs(b);
		double num3 = Math.Max(num, num2);
		if (num3 == 0.0)
		{
			return 0.0;
		}
		double num4 = num / num3;
		double num5 = num4 * num4;
		double num6 = num5 - 0.0 - num5;
		double num7 = num2 / num3;
		double num8 = num7 * num7 - num6;
		num5 += num8;
		return Math.Sqrt(num5) * num3;
	}

	public static double Clamp(double v, double low, double high)
	{
		if (!(v < low))
		{
			if (!(v > high))
			{
				return v;
			}
			return high;
		}
		return low;
	}

	public static double Clamp01(double v)
	{
		if (!(v < 0.0))
		{
			if (!(v > 1.0))
			{
				return v;
			}
			return 1.0;
		}
		return 0.0;
	}

	public static int ToInt32(double d)
	{
		if (double.IsNaN(d) || double.IsInfinity(d))
		{
			return 0;
		}
		double num = Math.Truncate(d) % 4294967296.0;
		if (num < 0.0)
		{
			num += 4294967296.0;
		}
		return (int)(uint)num;
	}

	public static byte TruncByte(double v)
	{
		int num = ToInt32(v);
		return (byte)((num >= 0) ? ((num > 255) ? 255u : ((uint)num)) : 0u);
	}

	public static byte RoundByte(double v)
	{
		if (double.IsNaN(v))
		{
			return 0;
		}
		double num = Round(v);
		return (byte)((num < 0.0) ? 0.0 : ((num > 255.0) ? 255.0 : num));
	}

	public static bool IsJsSpace(char c)
	{
		switch ((int)c)
		{
		case 9:
		case 10:
		case 11:
		case 12:
		case 13:
		case 32:
		case 160:
		case 5760:
		case 8232:
		case 8233:
		case 8239:
		case 8287:
		case 12288:
		case 65279:
			return true;
		case 8192:
		case 8193:
		case 8194:
		case 8195:
		case 8196:
		case 8197:
		case 8198:
		case 8199:
		case 8200:
		case 8201:
		case 8202:
			return true;
		default:
			return false;
		}
	}

	public static string JsTrim(string s)
	{
		int i = 0;
		int num;
		for (num = s.Length; i < num && IsJsSpace(s[i]); i++)
		{
		}
		while (num > i && IsJsSpace(s[num - 1]))
		{
			num--;
		}
		return s.Substring(i, num - i);
	}

	public static string WellFormed(string text)
	{
		StringBuilder stringBuilder = null;
		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];
			if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
			{
				stringBuilder?.Append(c).Append(text[i + 1]);
				i++;
			}
			else if (char.IsSurrogate(c))
			{
				if (stringBuilder == null)
				{
					stringBuilder = new StringBuilder(text, 0, i, text.Length);
				}
				stringBuilder.Append('\ufffd');
			}
			else
			{
				stringBuilder?.Append(c);
			}
		}
		return stringBuilder?.ToString() ?? text;
	}
}
