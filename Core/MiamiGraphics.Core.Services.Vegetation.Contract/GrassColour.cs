using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public static class GrassColour
{
	private sealed class DistantWeights
	{
		public required float[] Grass;

		public required float[] Sandy;

		public VegGrassRef? GrassRef;

		public VegGrassRef? SandRef;
	}

	public const string GrassDisplayGreen = "#4f9a2c";

	public const int FileStep48 = 48;

	public const int FieldSteps = 256;

	private const double GainLow = 0.12;

	private const double GainHigh = 2.2;

	private const double MaxSaturation = 1.6;

	private const double MaxRelative = 2.5;

	private const double Dark = 0.04;

	private const double HueKeep = 0.35;

	private const double MaxTurn = 0.45;

	private static readonly double DisplayGreenLuma = GreenLuma();

	public static readonly IReadOnlyList<double> DefaultBladeSheet = new double[3] { 0.36, 0.42, 0.22 };

	public static readonly IReadOnlyList<double> DefaultBladeMean = new double[3] { 0.45, 0.46, 0.35 };

	private static double Luma601(double r, double g, double b)
	{
		return 0.299 * r + 0.587 * g + 0.114 * b;
	}

	private static double GreenLuma()
	{
		byte[] array = VegetationColour.HexBytes("#4f9a2c");
		return Luma601((double)(int)array[0] / 255.0, (double)(int)array[1] / 255.0, (double)(int)array[2] / 255.0);
	}

	private static double WrapAngle(double angle)
	{
		double num;
		for (num = angle; num > Math.PI; num -= Math.PI * 2.0)
		{
		}
		for (; num < -Math.PI; num += Math.PI * 2.0)
		{
		}
		return num;
	}

	public static (double Y, double Cb, double Cr) ToYcc(double r, double g, double b)
	{
		double num = Luma601(r, g, b);
		return (Y: num, Cb: (b - num) * 0.564, Cr: (r - num) * 0.713);
	}

	public static (double R, double G, double B) FromYcc(double y, double cb, double cr)
	{
		if (y >= 1.0)
		{
			return (R: 1.0, G: 1.0, B: 1.0);
		}
		if (y <= 0.0)
		{
			return (R: 0.0, G: 0.0, B: 0.0);
		}
		double num = 1.402 * cr;
		double num2 = -0.344136 * cb - 0.714136 * cr;
		double num3 = 1.772 * cb;
		double scale = 1.0;
		Fit(num);
		Fit(num2);
		Fit(num3);
		return (R: y + num * scale, G: y + num2 * scale, B: y + num3 * scale);
		void Fit(double d)
		{
			if (d > 1E-09)
			{
				scale = Math.Min(scale, (1.0 - y) / d);
			}
			else if (d < -1E-09)
			{
				scale = Math.Min(scale, y / (0.0 - d));
			}
		}
	}

	public static VegGrassTarget GrassTarget(string hex, double? gain = null)
	{
		return GrassTarget(VegetationColour.HexBytes(hex), gain);
	}

	public static VegGrassTarget GrassTarget(IReadOnlyList<byte> rgb, double? gain = null)
	{
		(double Y, double Cb, double Cr) tuple = ToYcc((double)(int)rgb[0] / 255.0, (double)(int)rgb[1] / 255.0, (double)(int)rgb[2] / 255.0);
		double item = tuple.Y;
		double item2 = tuple.Cb;
		double item3 = tuple.Cr;
		double num = VegMath.Hypot(item2, item3);
		return new VegGrassTarget(item, Math.Atan2(item3, item2), Math.Min(1.6, num / Math.Max(item, 0.04)), gain ?? VegMath.Clamp(item / DisplayGreenLuma, 0.12, 2.2));
	}

	public static GrassReference GrassReference()
	{
		return new GrassReference();
	}

	public static (double R, double G, double B) ShiftGrass(double r, double g, double b, VegGrassTarget target, VegGrassRef reference, double lumaScale = 1.0, double hueKeep = 0.35)
	{
		(double Y, double Cb, double Cr) tuple = ToYcc(r, g, b);
		double item = tuple.Y;
		double item2 = tuple.Cb;
		double item3 = tuple.Cr;
		double num = item * target.Gain * lumaScale;
		double num2 = VegMath.Hypot(item2, item3);
		double num3 = VegMath.Clamp(num2 / Math.Max(item, 0.04) / reference.Saturation, 0.0, 2.5);
		double num4 = ((num2 > 0.0001) ? VegMath.Clamp(WrapAngle(Math.Atan2(item3, item2) - reference.Angle) * hueKeep, -0.45, 0.45) : 0.0);
		double num5 = target.Angle + num4;
		double num6 = target.Saturation * num3 * num;
		return FromYcc(num, num6 * Math.Cos(num5), num6 * Math.Sin(num5));
	}

	public static double GrassWeight(double h, double s)
	{
		if (s < 0.03 || h < 55.0 || h > 185.0)
		{
			return 0.0;
		}
		double num;
		if (h < 75.0)
		{
			num = (h - 55.0) / 20.0;
		}
		else
		{
			num = ((h > 165.0) ? ((185.0 - h) / 20.0) : 1.0);
		}
		double num2 = ((s < 0.1) ? ((s - 0.03) / 0.07) : 1.0);
		return num * num2;
	}

	public static double SandWeight(double h, double s, double l)
	{
		if (s < 0.1 || l < 0.14 || l > 0.9 || h < 14.0 || h > 66.0)
		{
			return 0.0;
		}
		double num;
		if (h < 22.0)
		{
			num = (h - 14.0) / 8.0;
		}
		else
		{
			num = ((h > 58.0) ? ((66.0 - h) / 8.0) : 1.0);
		}
		double num2 = ((s < 0.17) ? ((s - 0.1) / 0.07) : 1.0);
		double num3;
		if (l < 0.2)
		{
			num3 = (l - 0.14) / 0.06;
		}
		else
		{
			num3 = ((l > 0.84) ? ((0.9 - l) / 0.06) : 1.0);
		}
		return num * num2 * num3;
	}

	public static byte[] RecolourGrass(byte[] rgba, string? colour)
	{
		if (colour == null)
		{
			return rgba;
		}
		VegGrassTarget target = GrassTarget(colour);
		float[] array = new float[rgba.Length / 4];
		GrassReference grassReference = new GrassReference();
		int num = 0;
		for (int i = 0; i + 3 < rgba.Length; i += 4)
		{
			double r = (double)(int)rgba[i] / 255.0;
			double g = (double)(int)rgba[i + 1] / 255.0;
			double b = (double)(int)rgba[i + 2] / 255.0;
			(double H, double S, double L) tuple = VegetationColour.RgbToHsl(r, g, b);
			double item = tuple.H;
			double item2 = tuple.S;
			double num2 = GrassWeight(item, item2);
			array[num] = (float)num2;
			grassReference.Add(r, g, b, num2);
			num++;
		}
		VegGrassRef? vegGrassRef = grassReference.Result();
		if (vegGrassRef.HasValue)
		{
			VegGrassRef valueOrDefault = vegGrassRef.GetValueOrDefault();
			byte[] array2 = (byte[])rgba.Clone();
			int num3 = 0;
			for (int j = 0; j + 3 < rgba.Length; j += 4)
			{
				double num4 = array[num3];
				if (!(num4 <= 0.0))
				{
					double num5 = (double)(int)rgba[j] / 255.0;
					double num6 = (double)(int)rgba[j + 1] / 255.0;
					double num7 = (double)(int)rgba[j + 2] / 255.0;
					var (num8, num9, num10) = ShiftGrass(num5, num6, num7, target, valueOrDefault);
					array2[j] = VegMath.RoundByte((num5 + (num8 - num5) * num4) * 255.0);
					array2[j + 1] = VegMath.RoundByte((num6 + (num9 - num6) * num4) * 255.0);
					array2[j + 2] = VegMath.RoundByte((num7 + (num10 - num7) * num4) * 255.0);
				}
				num3++;
			}
			return array2;
		}
		return rgba;
	}

	private static DistantWeights Weigh(float[] colours, bool greens, bool sand)
	{
		int num = colours.Length / 3;
		float[] array = new float[num];
		float[] array2 = new float[num];
		GrassReference grassReference = new GrassReference();
		GrassReference grassReference2 = new GrassReference();
		for (int i = 0; i < num; i++)
		{
			double r = colours[i * 3];
			double g = colours[i * 3 + 1];
			double b = colours[i * 3 + 2];
			(double H, double S, double L) tuple = VegetationColour.RgbToHsl(r, g, b);
			double item = tuple.H;
			double item2 = tuple.S;
			double item3 = tuple.L;
			double num2 = (greens ? GrassWeight(item, item2) : 0.0);
			double num3 = (sand ? SandWeight(item, item2, item3) : 0.0);
			if (num2 >= num3 && num2 > 0.0)
			{
				array[i] = (float)num2;
				grassReference.Add(r, g, b, num2);
			}
			else if (num3 > 0.0)
			{
				array2[i] = (float)num3;
				grassReference2.Add(r, g, b, num3);
			}
		}
		return new DistantWeights
		{
			Grass = array,
			Sandy = array2,
			GrassRef = grassReference.Result(),
			SandRef = grassReference2.Result()
		};
	}

	private static (double R, double G, double B)? DistantShift(double r, double g, double b, int index, DistantWeights weights, VegGrassTarget target, double albedo)
	{
		double num = weights.Grass[index];
		double num2 = weights.Sandy[index];
		if (num > 0.0)
		{
			var (num3, num4, num5) = ShiftGrass(r, g, b, target, weights.GrassRef.Value);
			return (r + (num3 - r) * num, g + (num4 - g) * num, b + (num5 - b) * num);
		}
		if (num2 > 0.0)
		{
			VegGrassRef value = weights.SandRef.Value;
			double lumaScale = VegMath.Clamp(albedo / Math.Max(value.Y, 0.04), 0.25, 1.6);
			var (num6, num7, num8) = ShiftGrass(r, g, b, target, value, lumaScale);
			return (r + (num6 - r) * num2, g + (num7 - g) * num2, b + (num8 - b) * num2);
		}
		return null;
	}

	private static Func<byte[], VegGrassTarget> TargetCache(double? gain)
	{
		Dictionary<int, VegGrassTarget> cache = new Dictionary<int, VegGrassTarget>();
		return (byte[] colour) =>
		{
			int key = (colour[0] << 16) | (colour[1] << 8) | colour[2];
			if (!cache.TryGetValue(key, out var value))
			{
				value = (cache[key] = GrassTarget(colour, gain));
			}
			return value;
		};
	}

	public static byte[] RecolourDistantSand(byte[] rgba, int width, int height, Func<int, int, byte[]?> colourAt, DistantOptions options)
	{
		float[] array = new float[rgba.Length / 4 * 3];
		int num = 0;
		for (int i = 0; i + 3 < rgba.Length; i += 4)
		{
			array[num * 3] = (float)((double)(int)rgba[i] / 255.0);
			array[num * 3 + 1] = (float)((double)(int)rgba[i + 1] / 255.0);
			array[num * 3 + 2] = (float)((double)(int)rgba[i + 2] / 255.0);
			num++;
		}
		DistantWeights distantWeights = Weigh(array, options.Greens, options.Sand);
		if (!distantWeights.GrassRef.HasValue && !distantWeights.SandRef.HasValue)
		{
			return rgba;
		}
		Func<byte[], VegGrassTarget> func = TargetCache(options.Gain);
		byte[] array2 = (byte[])rgba.Clone();
		bool flag = false;
		for (int j = 0; j < height; j++)
		{
			for (int k = 0; k < width; k++)
			{
				int num2 = j * width + k;
				if (distantWeights.Grass[num2] <= 0f && distantWeights.Sandy[num2] <= 0f)
				{
					continue;
				}
				byte[] array3 = colourAt(k, j);
				if (array3 != null)
				{
					(double, double, double)? tuple = DistantShift(array[num2 * 3], array[num2 * 3 + 1], array[num2 * 3 + 2], num2, distantWeights, func(array3), options.Albedo);
					if (tuple.HasValue)
					{
						(double, double, double) valueOrDefault = tuple.GetValueOrDefault();
						int num3 = num2 * 4;
						array2[num3] = VegMath.RoundByte(valueOrDefault.Item1 * 255.0);
						array2[num3 + 1] = VegMath.RoundByte(valueOrDefault.Item2 * 255.0);
						array2[num3 + 2] = VegMath.RoundByte(valueOrDefault.Item3 * 255.0);
						flag = true;
					}
				}
			}
		}
		if (!flag)
		{
			return rgba;
		}
		return array2;
	}

	public static (float R, float G, float B) Unpack565(int value)
	{
		int num = (value >> 11) & 0x1F;
		int num2 = (value >> 5) & 0x3F;
		int num3 = value & 0x1F;
		return (R: (float)((double)((num << 3) | (num >> 2)) / 255.0), G: (float)((double)((num2 << 2) | (num2 >> 4)) / 255.0), B: (float)((double)((num3 << 3) | (num3 >> 2)) / 255.0));
	}

	public static int Pack565(double r, double g, double b)
	{
		return ((int)VegMath.Round(VegMath.Clamp(r, 0.0, 1.0) * 31.0) << 11) | ((int)VegMath.Round(VegMath.Clamp(g, 0.0, 1.0) * 63.0) << 5) | (int)VegMath.Round(VegMath.Clamp(b, 0.0, 1.0) * 31.0);
	}

	public static (ushort N0, ushort N1, uint Indices) RecolourDistantBlock(ushort c0, ushort c1, int n0, int n1, uint indices, bool dxt1)
	{
		if (dxt1)
		{
			if (c0 > c1)
			{
				if (n0 == n1 && n0 < 65535)
				{
					n0++;
				}
				else if (n0 == n1)
				{
					n1--;
				}
				if (n0 < n1)
				{
					int num = n1;
					n1 = n0;
					n0 = num;
					indices ^= 0x55555555;
				}
			}
			else if (n0 > n1)
			{
				int num2 = n1;
				n1 = n0;
				n0 = num2;
				uint num3 = 0u;
				for (int i = 0; i < 16; i++)
				{
					uint num4 = (indices >> i * 2) & 3;
					num3 |= ((num4 < 2) ? (num4 ^ 1) : num4) << i * 2;
				}
				indices = num3;
			}
		}
		return (N0: (ushort)n0, N1: (ushort)n1, Indices: indices);
	}

	public static bool RecolourDistantBlock(Span<byte> colourPart, int newC0, int newC1, bool dxt1)
	{
		ushort num = (ushort)(colourPart[0] | (colourPart[1] << 8));
		ushort num2 = (ushort)(colourPart[2] | (colourPart[3] << 8));
		uint indices = (uint)(colourPart[4] | (colourPart[5] << 8) | (colourPart[6] << 16) | (colourPart[7] << 24));
		var (num3, num4, num5) = RecolourDistantBlock(num, num2, newC0, newC1, indices, dxt1);
		if (num3 == num && num4 == num2)
		{
			return false;
		}
		colourPart[0] = (byte)num3;
		colourPart[1] = (byte)(num3 >> 8);
		colourPart[2] = (byte)num4;
		colourPart[3] = (byte)(num4 >> 8);
		colourPart[4] = (byte)num5;
		colourPart[5] = (byte)(num5 >> 8);
		colourPart[6] = (byte)(num5 >> 16);
		colourPart[7] = (byte)(num5 >> 24);
		return true;
	}

	public static byte[]? RecolourDistantBlocks(byte[] bytes, string format, int width, int height, Func<int, int, byte[]?> colourAt, DistantOptions options)
	{
		if (format != "DXT1" && format != "DXT3" && format != "DXT5")
		{
			return null;
		}
		int num = ((format == "DXT1") ? 8 : 16);
		int num2 = ((!(format == "DXT1")) ? 8 : 0);
		int num3 = Math.Max(1, (width + 3) / 4);
		int num4 = Math.Max(1, (height + 3) / 4);
		int num5 = num3 * num4;
		if (bytes.Length < num5 * num)
		{
			return null;
		}
		float[] colours = new float[num5 * 2 * 3];
		for (int i = 0; i < num5; i++)
		{
			for (int j = 0; j < 2; j++)
			{
				int num6 = i * num + num2 + j * 2;
				(float R, float G, float B) tuple = Unpack565(bytes[num6] | (bytes[num6 + 1] << 8));
				float item = tuple.R;
				float item2 = tuple.G;
				float item3 = tuple.B;
				int num7 = (i * 2 + j) * 3;
				colours[num7] = item;
				colours[num7 + 1] = item2;
				colours[num7 + 2] = item3;
			}
		}
		DistantWeights weights = Weigh(colours, options.Greens, options.Sand);
		if (!weights.GrassRef.HasValue && !weights.SandRef.HasValue)
		{
			return null;
		}
		Func<byte[], VegGrassTarget> func = TargetCache(options.Gain);
		byte[] array = bytes.AsSpan(0, num5 * num).ToArray();
		bool flag = false;
		for (int k = 0; k < num4; k++)
		{
			for (int l = 0; l < num3; l++)
			{
				int block = k * num3 + l;
				if (!(weights.Grass[block * 2] > 0f) && !(weights.Sandy[block * 2] > 0f) && !(weights.Grass[block * 2 + 1] > 0f) && !(weights.Sandy[block * 2 + 1] > 0f))
				{
					continue;
				}
				byte[] array2 = colourAt(Math.Min(width - 1, l * 4 + 2), Math.Min(height - 1, k * 4 + 2));
				VegGrassTarget target;
				if (array2 != null)
				{
					target = func(array2);
					int num8 = block * num + num2;
					ushort value = (ushort)(array[num8] | (array[num8 + 1] << 8));
					ushort value2 = (ushort)(array[num8 + 2] | (array[num8 + 3] << 8));
					int newC = Next(value, 0);
					int newC2 = Next(value2, 1);
					if (RecolourDistantBlock(array.AsSpan(num8, 8), newC, newC2, format == "DXT1"))
					{
						flag = true;
					}
				}
				int Next(int result, int end)
				{
					int num9 = block * 2 + end;
					(double, double, double)? tuple2 = DistantShift(colours[num9 * 3], colours[num9 * 3 + 1], colours[num9 * 3 + 2], num9, weights, target, options.Albedo);
					if (!tuple2.HasValue)
					{
						return result;
					}
					(double, double, double) valueOrDefault = tuple2.GetValueOrDefault();
					return Pack565(valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3);
				}
			}
		}
		if (!flag)
		{
			return null;
		}
		return array;
	}

	public static VegGrassRef BladeReference(IReadOnlyList<double> sheet, IReadOnlyList<double> mean)
	{
		GrassReference grassReference = new GrassReference();
		grassReference.Add(mean[0] * sheet[0], mean[1] * sheet[1], mean[2] * sheet[2]);
		return grassReference.Result().Value;
	}

	public static byte[] GrassInstanceColour(IReadOnlyList<byte> instance, VegGrassTarget target, IReadOnlyList<double> sheet, VegGrassRef reference)
	{
		double r = (double)(int)instance[0] / 255.0 * sheet[0];
		double g = (double)(int)instance[1] / 255.0 * sheet[1];
		double b = (double)(int)instance[2] / 255.0 * sheet[2];
		var (v, v2, v3) = ShiftGrass(r, g, b, target, reference);
		return new byte[3]
		{
			Channel(v, sheet[0]),
			Channel(v2, sheet[1]),
			Channel(v3, sheet[2])
		};
		static byte Channel(double num, double s)
		{
			return (byte)VegMath.Round(VegMath.Clamp(num / Math.Max(s, 0.02), 0.0, 1.0) * 255.0);
		}
	}

	public static double ShareAt(VegLook look, GrassFrame frame, double x, double y)
	{
		double num;
		if (look.Direction == "across")
		{
			num = (y - frame.South) / (frame.North - frame.South);
		}
		else
		{
			num = ((look.Direction == "height") ? (VegMath.Hypot(x - frame.CentreX, y - frame.CentreY) / frame.Radius) : ((x - frame.West) / (frame.East - frame.West)));
		}
		if (look.Mode != "line")
		{
			return Math.Min(1.0, Math.Max(0.0, num));
		}
		double num2 = num * ((look.Direction == "height") ? frame.Radius : ((look.Direction == "across") ? (frame.North - frame.South) : (frame.East - frame.West)));
		double num3 = look.Width * 200.0;
		return (num2 % num3 + num3) % num3 / num3;
	}

	public static Func<double, double, byte[]> Field(VegLook look, GrassFrame frame, int steps = 256)
	{
		byte[][] palette = new byte[steps + 1][];
		for (int i = 0; i <= steps; i++)
		{
			palette[i] = VegetationColour.EffectAt(look, (double)i / (double)steps);
		}
		return (double x, double y) => palette[(int)VegMath.Round(ShareAt(look, frame, x, y) * (double)steps)];
	}

	public static byte[] ColourAt(VegLook look, GrassFrame frame, double x, double y, int steps = 0)
	{
		double num = ShareAt(look, frame, x, y);
		return VegetationColour.EffectAt(look, (steps > 0) ? (VegMath.Round(num * (double)steps) / (double)steps) : num);
	}

	public static string FileColour(VegLook look, GrassFrame frame, double centreX, double centreY)
	{
		byte[] array = ColourAt(look, frame, centreX, centreY, 48);
		return VegetationColour.BytesHex((int)array[0], (int)array[1], (int)array[2]);
	}
}
