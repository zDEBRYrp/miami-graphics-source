using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public static class VegetationColour
{
	public const int Strip = 256;

	public const int AlphaCut = 8;

	public const double CardLeafRef = 63.0 / 255.0;

	private static IReadOnlyList<string> SpeciesOrder => VegetationWorld.SortedSpecies;

	public static string? NormalizeHex(string? value, string? fallback = null)
	{
		if (value == null)
		{
			return fallback;
		}
		string text = VegMath.JsTrim(value);
		if (text.Length == 7 && text[0] == '#' && AllHex(text, 1))
		{
			return text.ToLowerInvariant();
		}
		if (text.Length == 4 && text[0] == '#' && AllHex(text, 1))
		{
			return new string(new char[7]
			{
				'#',
				text[1],
				text[1],
				text[2],
				text[2],
				text[3],
				text[3]
			}).ToLowerInvariant();
		}
		return fallback;
	}

	private static bool AllHex(string text, int from)
	{
		for (int i = from; i < text.Length; i++)
		{
			char c = text[i];
			if ((c < '0' || c > '9') && (c < 'a' || c > 'f') && (c < 'A' || c > 'F'))
			{
				return false;
			}
		}
		return true;
	}

	public static byte[] HexBytes(string? hex)
	{
		string text = NormalizeHex(hex, "#000000");
		return new byte[3]
		{
			byte.Parse(text.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
			byte.Parse(text.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
			byte.Parse(text.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
		};
	}

	public static string BytesHex(double r, double g, double b)
	{
		return "#" + Part(r) + Part(g) + Part(b);
		static string Part(double v)
		{
			return ((int)Math.Max(0.0, Math.Min(255.0, VegMath.Round(v)))).ToString("x2", CultureInfo.InvariantCulture);
		}
	}

	public static (double H, double S, double L) RgbToHsl(double r, double g, double b)
	{
		double num = Math.Max(Math.Max(r, g), b);
		double num2 = Math.Min(Math.Min(r, g), b);
		double num3 = (num + num2) / 2.0;
		if (num == num2)
		{
			return (H: 0.0, S: 0.0, L: num3);
		}
		double num4 = num - num2;
		double item = ((num3 > 0.5) ? (num4 / (2.0 - num - num2)) : (num4 / (num + num2)));
		double num5;
		if (num == r)
		{
			num5 = (g - b) / num4 + (double)((g < b) ? 6 : 0);
		}
		else
		{
			num5 = ((num != g) ? ((r - g) / num4 + 4.0) : ((b - r) / num4 + 2.0));
		}
		return (H: num5 * 60.0, S: item, L: num3);
	}

	private static double HueChannel(double p, double q, double t)
	{
		double num = t;
		if (num < 0.0)
		{
			num++;
		}
		if (num > 1.0)
		{
			num--;
		}
		if (num < 1.0 / 6.0)
		{
			return p + (q - p) * 6.0 * num;
		}
		if (num < 0.5)
		{
			return q;
		}
		if (num < 2.0 / 3.0)
		{
			return p + (q - p) * (2.0 / 3.0 - num) * 6.0;
		}
		return p;
	}

	public static (double R, double G, double B) HslToRgb(double h, double s, double l)
	{
		if (s <= 0.0)
		{
			return (R: l, G: l, B: l);
		}
		double num = ((l < 0.5) ? (l * (1.0 + s)) : (l + s - l * s));
		double p = 2.0 * l - num;
		double num2 = (h % 360.0 + 360.0) % 360.0 / 360.0;
		return (R: HueChannel(p, num, num2 + 1.0 / 3.0), G: HueChannel(p, num, num2), B: HueChannel(p, num, num2 - 1.0 / 3.0));
	}

	public static double Luma709(double r, double g, double b)
	{
		return 0.2126 * r + 0.7152 * g + 0.0722 * b;
	}

	public static HslTarget TintTarget(string hex)
	{
		byte[] array = HexBytes(hex);
		var (h, s, l) = RgbToHsl((double)(int)array[0] / 255.0, (double)(int)array[1] / 255.0, (double)(int)array[2] / 255.0);
		return new HslTarget(h, s, l);
	}

	public static (double R, double G, double B) TintPixel(double r, double g, double b, HslTarget target, double reference = 0.5, double brightness = 1.0, double strength = 1.0, double? hue = null, double lift = 0.0)
	{
		double num = lift + (1.0 - lift) * (Luma709(r, g, b) / Math.Max(0.02, reference));
		double l = VegMath.Clamp01(target.L * num * brightness);
		var (num2, num3, num4) = HslToRgb(hue ?? target.H, target.S, l);
		return (R: r + (num2 - r) * strength, G: g + (num3 - g) * strength, B: b + (num4 - b) * strength);
	}

	public static VegLook NormalizeEffect(JsonElement? input, VegLook fallback)
	{
		return VegetationProject.NormalizeLook(input, fallback);
	}

	private static (double, double, double) EffectHslToRgb(double h, double s, double l)
	{
		if (s <= 0.0)
		{
			return (l, l, l);
		}
		double q = ((l < 0.5) ? (l * (1.0 + s)) : (l + s - l * s));
		double p = 2.0 * l - q;
		return (Channel(h + 1.0 / 3.0), Channel(h), Channel(h - 1.0 / 3.0));
		double Channel(double t)
		{
			double num = (t % 1.0 + 1.0) % 1.0;
			if (num < 1.0 / 6.0)
			{
				return p + (q - p) * 6.0 * num;
			}
			if (num < 0.5)
			{
				return q;
			}
			if (num < 2.0 / 3.0)
			{
				return p + (q - p) * (2.0 / 3.0 - num) * 6.0;
			}
			return p;
		}
	}

	private static (double, double, double) EffectRgbToHsl(double r, double g, double b)
	{
		double num = Math.Max(Math.Max(r, g), b);
		double num2 = Math.Min(Math.Min(r, g), b);
		double num3 = (num + num2) / 2.0;
		if (num == num2)
		{
			return (0.0, 0.0, num3);
		}
		double num4 = num - num2;
		double item = ((num3 > 0.5) ? (num4 / (2.0 - num - num2)) : (num4 / (num + num2)));
		return (((num == r) ? ((g - b) / num4 + (double)((g < b) ? 6 : 0)) : ((num == g) ? ((b - r) / num4 + 2.0) : ((r - g) / num4 + 4.0))) / 6.0, item, num3);
	}

	private static byte ToByte(double v)
	{
		return (byte)Math.Max(0.0, Math.Min(255.0, VegMath.Round(v * 255.0)));
	}

	private static byte[] ToBytes((double R, double G, double B) c)
	{
		return new byte[3]
		{
			ToByte(c.R),
			ToByte(c.G),
			ToByte(c.B)
		};
	}

	public static byte[] EffectAt(VegLook look, double t)
	{
		double num = Math.Min(1.0, Math.Max(0.0, double.IsNaN(t) ? 0.0 : t));
		switch (look.Mode)
		{
		case "solid":
			return HexBytes(look.Colour);
		case "line":
			return HexBytes((num < 0.5) ? look.Colour : look.Colour2);
		case "gradient":
		{
			byte[] a = HexBytes(look.Colour);
			byte[] b = HexBytes(look.Colour2);
			double A(int i) => a[i] / 255.0;
			double B(int i) => b[i] / 255.0;
			return ToBytes((R: A(0) + (B(0) - A(0)) * num, G: A(1) + (B(1) - A(1)) * num, B: A(2) + (B(2) - A(2)) * num));
		}
		case "rainbow":
			return ToBytes(EffectHslToRgb((double)look.Shift / 360.0 + num, 0.9, 0.55));
		default:
		{
			byte[] array = HexBytes(look.Colour);
			(double, double, double) tuple = EffectRgbToHsl((double)(int)array[0] / 255.0, (double)(int)array[1] / 255.0, (double)(int)array[2] / 255.0);
			double item = tuple.Item1;
			double item2 = tuple.Item2;
			double item3 = tuple.Item3;
			double num2 = Math.Sin(num * Math.PI * 2.0);
			return ToBytes(EffectHslToRgb(item + num2 * 50.0 / 360.0, Math.Max(0.35, item2), Math.Min(0.85, Math.Max(0.2, item3 + Math.Cos(num * Math.PI * 4.0) * 0.12))));
		}
		}
	}

	public static CompiledEffect CompileEffect(VegLook look)
	{
		byte[] array = new byte[768];
		HslTarget[] array2 = new HslTarget[256];
		for (int i = 0; i < 256; i++)
		{
			double t = ((look.Mode == "line") ? (((double)i + 0.5) / 256.0) : ((double)i / 255.0));
			byte[] array3 = EffectAt(look, t);
			array[i * 3] = array3[0];
			array[i * 3 + 1] = array3[1];
			array[i * 3 + 2] = array3[2];
			var (h, s, l) = RgbToHsl((double)(int)array3[0] / 255.0, (double)(int)array3[1] / 255.0, (double)(int)array3[2] / 255.0);
			array2[i] = new HslTarget(h, s, l);
		}
		return new CompiledEffect(look, array, array2);
	}

	public static int StripStep(CompiledEffect compiled, double t)
	{
		double num;
		if (t < 0.0)
		{
			num = 0.0;
		}
		else
		{
			num = ((t > 1.0) ? 1.0 : t);
		}
		if (!(compiled.Look.Mode == "line"))
		{
			return (int)VegMath.Round(num * 255.0);
		}
		return (int)Math.Min(255.0, Math.Floor(num * 256.0));
	}

	public static bool Keep(int px, int py, int level, int salt, double share)
	{
		if (share >= 1.0)
		{
			return true;
		}
		if (share <= 0.0)
		{
			return false;
		}
		int num = (px << level) * 374761393 + (py << level) * 668265263 + salt * -2048144777;
		int num2 = (num ^ (num >>> 13)) * 1274126177;
		return (double)(uint)((num2 ^ (num2 >>> 16)) & 0xFFFF) / 65536.0 < share;
	}

	public static double LeafWeight(double r, double g, double b)
	{
		double num = g - Math.Max(r, b * 0.9);
		if (num <= -6.0)
		{
			return 0.0;
		}
		if (num >= 6.0)
		{
			return 1.0;
		}
		return (num + 6.0) / 12.0;
	}

	public static double WallLeafWeight(double r, double g, double b)
	{
		double num = g - Math.Max(r, b * 0.9);
		if (!(num <= 0.0))
		{
			if (!(num >= 6.0))
			{
				return num / 6.0;
			}
			return 1.0;
		}
		return 0.0;
	}

	public static byte[] RecolourLeafLevel(byte[] rgba, int width, int height, LeafOptions options)
	{
		CompiledEffect compiled = options.Compiled;
		double foliage = options.Foliage;
		if (compiled == null && (foliage >= 100.0 || options.Opaque))
		{
			return rgba;
		}
		Func<double, double, double, double> func;
		if (options.Card)
		{
			func = LeafWeight;
		}
		else
		{
			func = (options.LeafOnly ? new Func<double, double, double, double>(WallLeafWeight) : null);
		}
		double num = 0.0;
		int num2 = 0;
		for (int i = 0; i + 3 < rgba.Length; i += 4)
		{
			if (rgba[i + 3] >= 8 && (func == null || !(func((int)rgba[i], (int)rgba[i + 1], (int)rgba[i + 2]) < 0.5)))
			{
				num += Luma709((int)rgba[i], (int)rgba[i + 1], (int)rgba[i + 2]) / 255.0;
				num2++;
			}
		}
		if (num2 == 0)
		{
			return rgba;
		}
		double num3 = Math.Max(0.04, options.Card ? Math.Max(63.0 / 255.0, num / (double)num2) : (num / (double)num2));
		double share = foliage / 100.0;
		string text = compiled?.Look.Direction;
		byte[] array = (byte[])rgba.Clone();
		for (int j = 0; j < height; j++)
		{
			for (int k = 0; k < width; k++)
			{
				int num4 = (j * width + k) * 4;
				int num5 = rgba[num4];
				int num6 = rgba[num4 + 1];
				int num7 = rgba[num4 + 2];
				if (rgba[num4 + 3] < 8)
				{
					continue;
				}
				double num8 = func?.Invoke(num5, num6, num7) ?? 1.0;
				if (!(num8 <= 0.0))
				{
					if (num8 >= 0.5 && !options.Opaque && !Keep(k, j, options.Level, options.Salt, share))
					{
						array[num4 + 3] = 0;
					}
					else if (compiled != null)
					{
						double t;
						if (text == "across")
						{
							t = ((double)j + 0.5) / (double)height;
						}
						else
						{
							t = ((text == "height") ? (Luma709(num5, num6, num7) / 255.0 / Math.Max(0.05, num3 * 2.0)) : options.Species);
						}
						var (num9, num10, num11) = TintPixel((double)num5 / 255.0, (double)num6 / 255.0, (double)num7 / 255.0, compiled.Targets[StripStep(compiled, t)], num3);
						array[num4] = VegMath.TruncByte((double)num5 + (num9 * 255.0 - (double)num5) * num8);
						array[num4 + 1] = VegMath.TruncByte((double)num6 + (num10 * 255.0 - (double)num6) * num8);
						array[num4 + 2] = VegMath.TruncByte((double)num7 + (num11 * 255.0 - (double)num7) * num8);
					}
				}
			}
		}
		return array;
	}

	public static double SpeciesShare(string id)
	{
		IReadOnlyList<string> speciesOrder = SpeciesOrder;
		for (int i = 0; i < speciesOrder.Count; i++)
		{
			if (speciesOrder[i] == id)
			{
				return (double)i / (double)(speciesOrder.Count - 1);
			}
		}
		return 0.5;
	}

	public static double BushShare(string name)
	{
		string text = VegetationWorld.StripExtension(name.ToLowerInvariant());
		string[] array = new string[3] { "+hidr", "+hifr", "+hi" };
		string text3;
		foreach (string text2 in array)
		{
			if (text.EndsWith(text2, StringComparison.Ordinal))
			{
				text3 = text;
				int length = text2.Length;
				text = text3.Substring(0, text3.Length - length);
				break;
			}
		}
		uint num = 2166136261u;
		text3 = text;
		foreach (char c in text3)
		{
			num = (num ^ c) * 16777619;
		}
		return (double)(num % 1000) / 999.0;
	}

	public static uint Joaat(string text)
	{
		string text2 = text.ToLowerInvariant();
		uint num = 0u;
		string text3 = text2;
		foreach (char c in text3)
		{
			num += c;
			num += num << 10;
			num ^= num >> 6;
		}
		num += num << 3;
		num ^= num >> 11;
		return num + (num << 15);
	}

	public static int LeafSalt(string texture)
	{
		return (int)(Joaat(texture) & 0xFFFF);
	}
}
