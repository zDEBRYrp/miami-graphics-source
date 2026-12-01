using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Roads;

public static class RoadsLookEngine
{
	private readonly record struct SheetStats(double Mean, double YellowMean, double WhiteMean);

	private sealed class SheetLook
	{
		public bool Paint;

		public RoadFillMode Mode;

		public double R;

		public double G;

		public double B;

		public double R2;

		public double G2;

		public double B2;

		public double Cos;

		public double Sin;

		public double Norm;

		public RoadsImage? Image;

		public double Repeat;

		public double Shading;

		public double Wear;

		public double Bright;

		public double Contrast;

		public double Clean;

		public static SheetLook For(RoadsLook look, RoadPart part, bool far, Func<string, RoadsImage?>? images)
		{
			SheetLook sheetLook = new SheetLook();
			if (part == RoadPart.Markings)
			{
				return sheetLook;
			}
			RoadPartLook roadPartLook = look.Part(part);
			sheetLook.Paint = roadPartLook.Enabled && (!far || roadPartLook.Far);
			if (!sheetLook.Paint)
			{
				return sheetLook;
			}
			sheetLook.Mode = roadPartLook.Mode;
			SheetLook sheetLook2 = sheetLook;
			SheetLook sheetLook3 = sheetLook;
			(double, double, double) tuple = RoadsLook.ParseColor(roadPartLook.Color);
			sheetLook.R = tuple.Item1;
			sheetLook2.G = tuple.Item2;
			sheetLook3.B = tuple.Item3;
			sheetLook3 = sheetLook;
			sheetLook2 = sheetLook;
			tuple = RoadsLook.ParseColor(roadPartLook.Color2);
			sheetLook.R2 = tuple.Item1;
			sheetLook3.G2 = tuple.Item2;
			sheetLook2.B2 = tuple.Item3;
			double num = roadPartLook.GradientAngle * Math.PI / 180.0;
			sheetLook.Cos = Math.Cos(num);
			sheetLook.Sin = Math.Sin(num);
			sheetLook.Norm = Math.Abs(sheetLook.Cos) + Math.Abs(sheetLook.Sin);
			RoadFillMode mode = sheetLook.Mode;
			if ((uint)(mode - 2) <= 1u)
			{
				string imageId = roadPartLook.ImageId;
				sheetLook.Image = ((imageId == null || imageId.Length <= 0) ? null : images?.Invoke(imageId));
				if ((object)sheetLook.Image == null)
				{
					sheetLook.Mode = RoadFillMode.Color;
				}
			}
			sheetLook.Repeat = Math.Clamp(roadPartLook.PatternRepeat, 1.0, 16.0);
			bool flag = sheetLook.Mode == RoadFillMode.Solid;
			sheetLook.Shading = (flag ? 0.0 : (Math.Clamp(roadPartLook.Shading, 0.0, 100.0) / 100.0));
			sheetLook.Wear = (flag ? 0.0 : (Math.Clamp(roadPartLook.Wear, 0.0, 100.0) / 100.0));
			sheetLook.Bright = Math.Clamp(roadPartLook.Brightness, -100.0, 100.0) / 100.0;
			sheetLook.Contrast = Math.Clamp(roadPartLook.Contrast, -100.0, 100.0) / 100.0;
			sheetLook.Clean = (flag ? 0.0 : (Math.Clamp(roadPartLook.Clean, 0.0, 100.0) / 100.0));
			return sheetLook;
		}

		public (double R, double G, double B) Target(double u, double v)
		{
			switch (Mode)
			{
			case RoadFillMode.Gradient:
			{
				double value = ((Norm > 0.0) ? (0.5 + ((u - 0.5) * Cos + (v - 0.5) * Sin) / Norm) : 0.5);
				value = Math.Clamp(value, 0.0, 1.0);
				return (R: R + (R2 - R) * value, G: G + (G2 - G) * value, B: B + (B2 - B) * value);
			}
			case RoadFillMode.Pattern:
			{
				double num = u * Repeat;
				double num2 = v * Repeat;
				return Sample(Image, num - Math.Floor(num), num2 - Math.Floor(num2), wrap: true);
			}
			case RoadFillMode.Image:
				return Sample(Image, u, v, wrap: false);
			default:
				return (R: R, G: G, B: B);
			}
		}
	}

	public const double YellowHueMin = 28.0;

	public const double YellowHueMax = 70.0;

	public const double YellowSatMin = 0.35;

	public const double DecalYellowSatMin = 0.25;

	public const double WhiteLightMin = 0.4;

	public const double WhiteSatMax = 0.2;

	public const double WhiteAboveFloor = 0.2;

	public const double WhiteChromaMax = 0.12;

	public const double StripeDensityMin = 0.5;

	public const double RedHueMax = 15.0;

	public const double RedHueMin2 = 340.0;

	public const double RedSatMin = 0.3;

	private const byte None = 0;

	private const byte Yellow = 1;

	private const byte White = 2;

	private const byte Red = 3;

	public const double AtlasChromaFull = 0.08;

	public const double AtlasChromaZero = 0.12;

	public const double AtlasSplitMin = 0.15;

	public const double AtlasClassMin = 0.1;

	public const double AtlasUnsplitLuma = 0.62;

	public const double AtlasSoft = 0.03;

	public static (double H, double S, double L) Hsl(double r, double g, double b)
	{
		double num = Math.Max(r, Math.Max(g, b));
		double num2 = Math.Min(r, Math.Min(g, b));
		double num3 = (num + num2) / 2.0;
		double num4 = num - num2;
		if (num4 <= 0.0)
		{
			return (H: 0.0, S: 0.0, L: num3);
		}
		double item = num4 / (1.0 - Math.Abs(2.0 * num3 - 1.0));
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

	public static double Luma(double r, double g, double b)
	{
		return 0.299 * r + 0.587 * g + 0.114 * b;
	}

	private static bool IsYellow(double h, double s, double l, double satMin)
	{
		if (h >= 28.0 && h <= 70.0 && s >= satMin && l >= 0.2)
		{
			return l <= 0.92;
		}
		return false;
	}

	private static bool IsRed(double h, double s, double l)
	{
		if ((h <= 15.0 || h >= 340.0) && s >= 0.3 && l >= 0.15)
		{
			return l <= 0.85;
		}
		return false;
	}

	public static List<RoadsTextureCodec.Level>? Apply(RoadsLook look, RoadPart part, bool far, IReadOnlyList<RoadsTextureCodec.Level> levels, Func<string, RoadsImage?>? images = null, bool atlas = false)
	{
		if (levels.Count == 0 || !look.Touches(part, far))
		{
			return null;
		}
		if (atlas)
		{
			return ApplyAtlas(look, part, far, levels, images);
		}
		RoadsTextureCodec.Level level = levels[0];
		int num = level.Width * level.Height;
		byte[] array = null;
		if ((part == RoadPart.Asphalt || part == RoadPart.Sidewalk) ? true : false)
		{
			array = MarkingClasses(level, part);
		}
		SheetStats st = Stats(level, array);
		List<RoadsTextureCodec.Level> list = new List<RoadsTextureCodec.Level>(levels.Count);
		double[] array2 = null;
		double[] array3 = null;
		double[] array4 = null;
		if (array != null)
		{
			array2 = new double[num];
			array3 = new double[num];
			array4 = new double[num];
			for (int i = 0; i < num; i++)
			{
				array2[i] = ((array[i] == 1) ? 1 : 0);
				array3[i] = ((array[i] == 2) ? 1 : 0);
				array4[i] = ((array[i] == 3) ? 1 : 0);
			}
		}
		SheetLook sl = SheetLook.For(look, part, far, images);
		for (int j = 0; j < levels.Count; j++)
		{
			RoadsTextureCodec.Level level2 = levels[j];
			if (j > 0 && array2 != null)
			{
				int width = levels[j - 1].Width;
				int height = levels[j - 1].Height;
				array2 = Halve(array2, width, height);
				array3 = Halve(array3, width, height);
				array4 = Halve(array4, width, height);
			}
			list.Add(new RoadsTextureCodec.Level(level2.Width, level2.Height, (part == RoadPart.Markings) ? Decal(level2, look.Markings) : Sheet(level2, part, sl, st, look.Markings, array2, array3, array4)));
		}
		return list;
	}

	private static List<RoadsTextureCodec.Level>? ApplyAtlas(RoadsLook look, RoadPart part, bool far, IReadOnlyList<RoadsTextureCodec.Level> levels, Func<string, RoadsImage?>? images)
	{
		if (part != RoadPart.Asphalt)
		{
			return null;
		}
		SheetLook sheetLook = SheetLook.For(look, part, far, images);
		if (!sheetLook.Paint)
		{
			return null;
		}
		double[] array = AtlasMask(levels[0]);
		SheetStats st = AtlasStats(levels[0], array);
		List<RoadsTextureCodec.Level> list = new List<RoadsTextureCodec.Level>(levels.Count);
		RoadMarkingsLook mk = new RoadMarkingsLook();
		for (int i = 0; i < levels.Count; i++)
		{
			RoadsTextureCodec.Level level = levels[i];
			if (i > 0)
			{
				array = Halve(array, levels[i - 1].Width, levels[i - 1].Height);
			}
			list.Add(new RoadsTextureCodec.Level(level.Width, level.Height, Sheet(level, part, sheetLook, st, mk, null, null, null, array)));
		}
		return list;
	}

	public static double[] AtlasMask(RoadsTextureCodec.Level l0)
	{
		int num = l0.Width * l0.Height;
		byte[] rgba = l0.Rgba;
		double[] array = new double[256];
		double num2 = 0.0;
		for (int i = 0; i < num; i++)
		{
			int num3 = i * 4;
			if (rgba[num3 + 3] >= 128)
			{
				double num4 = (double)(int)rgba[num3] / 255.0;
				double num5 = (double)(int)rgba[num3 + 1] / 255.0;
				double num6 = (double)(int)rgba[num3 + 2] / 255.0;
				if (!(Math.Max(num4, Math.Max(num5, num6)) - Math.Min(num4, Math.Min(num5, num6)) > 0.08))
				{
					array[ToByte(Luma(num4, num5, num6))]++;
					num2++;
				}
			}
		}
		double num7 = 0.62;
		if (num2 > 0.0)
		{
			double num8 = 0.0;
			for (int j = 0; j < 256; j++)
			{
				num8 += (double)j * array[j];
			}
			double num9 = 0.0;
			double num10 = 0.0;
			double num11 = -1.0;
			double num12 = 0.0;
			double num13 = 0.0;
			double num14 = 0.0;
			int num15 = -1;
			for (int k = 0; k < 255; k++)
			{
				num9 += array[k];
				num10 += (double)k * array[k];
				double num16 = num2 - num9;
				if (!(num9 <= 0.0) && !(num16 <= 0.0))
				{
					double num17 = num10 / num9;
					double num18 = (num8 - num10) / num16;
					double num19 = num18 - num17;
					double num20 = num9 * num16 * num19 * num19;
					if (num20 > num11)
					{
						num11 = num20;
						num15 = k;
						num12 = num17;
						num13 = num18;
						num14 = num9;
					}
				}
			}
			if (num15 >= 0 && num14 / num2 >= 0.1 && (num2 - num14) / num2 >= 0.1 && (num13 - num12) / 255.0 >= 0.15)
			{
				num7 = ((double)num15 + 0.5) / 255.0;
			}
		}
		double[] array2 = new double[num];
		for (int m = 0; m < num; m++)
		{
			int num21 = m * 4;
			if (rgba[num21 + 3] >= 128)
			{
				double num22 = (double)(int)rgba[num21] / 255.0;
				double num23 = (double)(int)rgba[num21 + 1] / 255.0;
				double num24 = (double)(int)rgba[num21 + 2] / 255.0;
				double num25 = Math.Max(num22, Math.Max(num23, num24)) - Math.Min(num22, Math.Min(num23, num24));
				double num26 = Math.Clamp((0.12 - num25) / 0.039999999999999994, 0.0, 1.0);
				double num27 = Math.Clamp((num7 + 0.03 - Luma(num22, num23, num24)) / 0.06, 0.0, 1.0);
				array2[m] = num26 * num27;
			}
		}
		return array2;
	}

	private static SheetStats AtlasStats(RoadsTextureCodec.Level l0, double[] mask)
	{
		double num = 0.0;
		double num2 = 0.0;
		byte[] rgba = l0.Rgba;
		for (int i = 0; i < mask.Length; i++)
		{
			if (!(mask[i] <= 0.0))
			{
				int num3 = i * 4;
				num += Luma((double)(int)rgba[num3] / 255.0, (double)(int)rgba[num3 + 1] / 255.0, (double)(int)rgba[num3 + 2] / 255.0) * mask[i];
				num2 += mask[i];
			}
		}
		if (!(num2 >= 1.0))
		{
			return Stats(l0, null);
		}
		return new SheetStats(num / num2, 0.6, 0.85);
	}

	private static SheetStats Stats(RoadsTextureCodec.Level l0, byte[]? cls)
	{
		double num = 0.0;
		double num2 = 0.0;
		double num3 = 0.0;
		long num4 = 0L;
		long num5 = 0L;
		long num6 = 0L;
		byte[] rgba = l0.Rgba;
		int num7 = l0.Width * l0.Height;
		for (int i = 0; i < num7; i++)
		{
			int num8 = i * 4;
			if (rgba[num8 + 3] >= 128)
			{
				double num9 = Luma((double)(int)rgba[num8] / 255.0, (double)(int)rgba[num8 + 1] / 255.0, (double)(int)rgba[num8 + 2] / 255.0);
				switch ((byte)((cls != null) ? cls[i] : 0))
				{
				case 1:
					num2 += num9;
					num5++;
					break;
				case 2:
					num3 += num9;
					num6++;
					break;
				default:
					num += num9;
					num4++;
					break;
				}
			}
		}
		if (num4 == 0L)
		{
			for (int j = 0; j < num7; j++)
			{
				int num10 = j * 4;
				num += Luma((double)(int)rgba[num10] / 255.0, (double)(int)rgba[num10 + 1] / 255.0, (double)(int)rgba[num10 + 2] / 255.0);
			}
			num4 = Math.Max(1, num7);
		}
		return new SheetStats(num / (double)num4, (num5 > 0) ? (num2 / (double)num5) : 0.6, (num6 > 0) ? (num3 / (double)num6) : 0.85);
	}

	private static byte[] MarkingClasses(RoadsTextureCodec.Level l0, RoadPart part)
	{
		int width = l0.Width;
		int height = l0.Height;
		int num = width * height;
		byte[] rgba = l0.Rgba;
		byte[] array = new byte[num];
		long[] array2 = new long[256];
		long num2 = 0L;
		for (int i = 0; i < num; i++)
		{
			int num3 = i * 4;
			if (rgba[num3 + 3] >= 128)
			{
				array2[ToByte(Luma((double)(int)rgba[num3] / 255.0, (double)(int)rgba[num3 + 1] / 255.0, (double)(int)rgba[num3 + 2] / 255.0))]++;
				num2++;
			}
		}
		double num4 = (double)Percentile(array2, num2, 0.3) / 255.0;
		for (int j = 0; j < num; j++)
		{
			int num5 = j * 4;
			if (rgba[num5 + 3] >= 128)
			{
				double num6 = (double)(int)rgba[num5] / 255.0;
				double num7 = (double)(int)rgba[num5 + 1] / 255.0;
				double num8 = (double)(int)rgba[num5 + 2] / 255.0;
				var (h, num9, num10) = Hsl(num6, num7, num8);
				if (IsYellow(h, num9, num10, 0.35))
				{
					array[j] = 1;
				}
				else if (part == RoadPart.Sidewalk && IsRed(h, num9, num10))
				{
					array[j] = 3;
				}
				else if (part == RoadPart.Asphalt && num10 >= 0.4 && (num9 <= 0.2 || Math.Max(num6, Math.Max(num7, num8)) - Math.Min(num6, Math.Min(num7, num8)) <= 0.12) && Luma(num6, num7, num8) >= num4 + 0.2)
				{
					array[j] = 2;
				}
			}
		}
		KeepLongStripes(array, width, height);
		return array;
	}

	private static int Percentile(long[] hist, long count, double p)
	{
		if (count == 0L)
		{
			return 128;
		}
		long num = (long)Math.Ceiling((double)count * p);
		long num2 = 0L;
		for (int i = 0; i < 256; i++)
		{
			num2 += hist[i];
			if (num2 >= num)
			{
				return i;
			}
		}
		return 255;
	}

	private static void KeepLongStripes(byte[] cls, int w, int h)
	{
		int num = w * h;
		int r = Math.Clamp(Math.Min(w, h) / 256, 1, 4);
		int num2 = Math.Max(4, Math.Min(w, h) / 16);
		Stack<int> stack = new Stack<int>();
		List<int> list = new List<int>();
		int num3 = Math.Min(w, h) / 512;
		byte[] array = new byte[3] { 1, 2, 3 };
		foreach (byte b in array)
		{
			byte[] array2 = new byte[num];
			for (int j = 0; j < num; j++)
			{
				array2[j] = ((cls[j] == b) ? ((byte)1) : ((byte)0));
			}
			if (num3 > 0)
			{
				bool[] array3 = Dilate(ToBytes(Erode(array2, w, h, num3)), 1, w, h, num3);
				for (int k = 0; k < num; k++)
				{
					if (cls[k] == b && !array3[k])
					{
						cls[k] = 0;
					}
				}
			}
			bool[] array4 = Dilate(cls, b, w, h, r);
			bool[] array5 = Erode(ToBytes(array4), w, h, r);
			bool[] array6 = new bool[num];
			for (int l = 0; l < num; l++)
			{
				if (array6[l] || !array4[l])
				{
					continue;
				}
				list.Clear();
				stack.Push(l);
				array6[l] = true;
				int num4 = int.MaxValue;
				int num5 = -1;
				int num6 = int.MaxValue;
				int num7 = -1;
				while (stack.Count > 0)
				{
					int num8 = stack.Pop();
					list.Add(num8);
					int num9 = num8 % w;
					int num10 = num8 / w;
					if (num9 < num4)
					{
						num4 = num9;
					}
					if (num9 > num5)
					{
						num5 = num9;
					}
					if (num10 < num6)
					{
						num6 = num10;
					}
					if (num10 > num7)
					{
						num7 = num10;
					}
					if (num9 > 0 && !array6[num8 - 1] && array4[num8 - 1])
					{
						array6[num8 - 1] = true;
						stack.Push(num8 - 1);
					}
					if (num9 < w - 1 && !array6[num8 + 1] && array4[num8 + 1])
					{
						array6[num8 + 1] = true;
						stack.Push(num8 + 1);
					}
					if (num10 > 0 && !array6[num8 - w] && array4[num8 - w])
					{
						array6[num8 - w] = true;
						stack.Push(num8 - w);
					}
					if (num10 < h - 1 && !array6[num8 + w] && array4[num8 + w])
					{
						array6[num8 + w] = true;
						stack.Push(num8 + w);
					}
				}
				int val = num5 - num4 + 1;
				int val2 = num7 - num6 + 1;
				int num11 = Math.Max(val, val2);
				int num12 = Math.Min(val, val2);
				int num13 = 0;
				int num14 = 0;
				foreach (int item in list)
				{
					if (cls[item] == b)
					{
						num13++;
					}
					if (array5[item])
					{
						num14++;
					}
				}
				if (num11 < num2 || num11 * 2 < num12 * 5 || !((double)num13 >= 0.5 * (double)Math.Max(1, num14)))
				{
					foreach (int item2 in list)
					{
						if (cls[item2] == b)
						{
							cls[item2] = 0;
						}
					}
				}
				else
				{
					if (num3 <= 0)
					{
						continue;
					}
					foreach (int item3 in list)
					{
						if (array2[item3] == 1 && cls[item3] == 0)
						{
							cls[item3] = b;
						}
					}
				}
			}
		}
	}

	private static byte[] ToBytes(bool[] m)
	{
		byte[] array = new byte[m.Length];
		for (int i = 0; i < m.Length; i++)
		{
			array[i] = (m[i] ? ((byte)1) : ((byte)0));
		}
		return array;
	}

	private static bool[] Erode(byte[] mask, int w, int h, int r)
	{
		byte[] array = new byte[mask.Length];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = ((mask[i] == 0) ? ((byte)1) : ((byte)0));
		}
		bool[] array2 = Dilate(array, 1, w, h, r);
		for (int j = 0; j < array2.Length; j++)
		{
			array2[j] = !array2[j];
		}
		return array2;
	}

	private static bool[] Dilate(byte[] cls, byte c, int w, int h, int r)
	{
		bool[] array = new bool[w * h];
		for (int i = 0; i < h; i++)
		{
			int num = -1000000;
			for (int j = 0; j < w; j++)
			{
				if (cls[i * w + j] == c)
				{
					num = j;
				}
				if (j - num <= r)
				{
					array[i * w + j] = true;
				}
			}
			num = 1000000;
			for (int num2 = w - 1; num2 >= 0; num2--)
			{
				if (cls[i * w + num2] == c)
				{
					num = num2;
				}
				if (num - num2 <= r)
				{
					array[i * w + num2] = true;
				}
			}
		}
		bool[] array2 = new bool[w * h];
		for (int k = 0; k < w; k++)
		{
			int num3 = -1000000;
			for (int l = 0; l < h; l++)
			{
				if (array[l * w + k])
				{
					num3 = l;
				}
				if (l - num3 <= r)
				{
					array2[l * w + k] = true;
				}
			}
			num3 = 1000000;
			for (int num4 = h - 1; num4 >= 0; num4--)
			{
				if (array[num4 * w + k])
				{
					num3 = num4;
				}
				if (num3 - num4 <= r)
				{
					array2[num4 * w + k] = true;
				}
			}
		}
		return array2;
	}

	public static double[] Halve(double[] v, int w, int h)
	{
		int num = Math.Max(1, w / 2);
		int num2 = Math.Max(1, h / 2);
		double[] array = new double[num * num2];
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				int num3 = Math.Min(w - 1, j * 2);
				int num4 = Math.Min(w - 1, j * 2 + 1);
				int num5 = Math.Min(h - 1, i * 2);
				int num6 = Math.Min(h - 1, i * 2 + 1);
				array[i * num + j] = (v[num5 * w + num3] + v[num5 * w + num4] + v[num6 * w + num3] + v[num6 * w + num4]) / 4.0;
			}
		}
		return array;
	}

	private static (double R, double G, double B) Sample(RoadsImage img, double u, double v, bool wrap)
	{
		double num = u * (double)img.Width - 0.5;
		double num2 = v * (double)img.Height - 0.5;
		int num3 = (int)Math.Floor(num);
		int num4 = (int)Math.Floor(num2);
		double fx = num - (double)num3;
		double fy = num2 - (double)num4;
		int ax = Wrap(num3, img.Width);
		int bx = Wrap(num3 + 1, img.Width);
		int ay = Wrap(num4, img.Height);
		int by = Wrap(num4 + 1, img.Height);
		return (R: Ch(0), G: Ch(1), B: Ch(2));
		double C(int xx, int yy, int ch)
		{
			return (double)(int)img.Rgba[(yy * img.Width + xx) * 4 + ch] / 255.0;
		}
		double Ch(int ch)
		{
			double num5 = C(ax, ay, ch) + (C(bx, ay, ch) - C(ax, ay, ch)) * fx;
			double num6 = C(ax, by, ch) + (C(bx, by, ch) - C(ax, by, ch)) * fx;
			return num5 + (num6 - num5) * fy;
		}
		int Wrap(int i, int n)
		{
			if (!wrap)
			{
				return Math.Clamp(i, 0, n - 1);
			}
			return (i % n + n) % n;
		}
	}

	private static byte[] Sheet(RoadsTextureCodec.Level L, RoadPart part, SheetLook sl, SheetStats st, RoadMarkingsLook mk, double[]? yel, double[]? whi, double[]? red, double[]? atl = null)
	{
		int width = L.Width;
		int height = L.Height;
		int num = width * height;
		byte[] rgba = L.Rgba;
		byte[] array = (byte[])rgba.Clone();
		double num2 = Math.Max(st.Mean, 0.02);
		bool flag = mk.Yellow.Hide && part == RoadPart.Asphalt;
		bool flag2 = mk.White.Hide && part == RoadPart.Asphalt;
		double[] array2 = null;
		if ((flag | flag2) && yel != null)
		{
			double[] array3 = new double[num];
			for (int i = 0; i < num; i++)
			{
				array3[i] = Math.Min(1.0, (flag ? yel[i] : 0.0) + (flag2 ? whi[i] : 0.0));
			}
			array2 = PushPullFill(rgba, array3, width, height);
		}
		double[] array4 = ((sl.Paint && sl.Clean > 0.0) ? LowPass(rgba, width, height, yel, whi, red, num2, atl) : null);
		for (int j = 0; j < height; j++)
		{
			for (int k = 0; k < width; k++)
			{
				int num3 = j * width + k;
				int num4 = num3 * 4;
				double num5 = (double)(int)rgba[num4] / 255.0;
				double num6 = (double)(int)rgba[num4 + 1] / 255.0;
				double num7 = (double)(int)rgba[num4 + 2] / 255.0;
				double num8 = ((yel != null) ? yel[num3] : 0.0);
				double num9 = ((whi != null) ? whi[num3] : 0.0);
				double num10 = ((red != null) ? red[num3] : 0.0);
				double num11 = num5;
				double num12 = num6;
				double num13 = num7;
				if (array2 != null)
				{
					double num14 = Math.Min(1.0, (flag ? num8 : 0.0) + (flag2 ? num9 : 0.0));
					if (num14 > 0.0)
					{
						num11 = num5 + (array2[num3 * 3] - num5) * num14;
						num12 = num6 + (array2[num3 * 3 + 1] - num6) * num14;
						num13 = num7 + (array2[num3 * 3 + 2] - num7) * num14;
					}
				}
				double num15;
				double num16;
				double num17;
				if (sl.Paint)
				{
					(num15, num16, num17) = Paint(sl, num11, num12, num13, num2, ((double)k + 0.5) / (double)width, ((double)j + 0.5) / (double)height, (array4 != null) ? array4[num3] : num2);
				}
				else
				{
					double num18 = num11;
					double num19 = num12;
					double num20 = num13;
					num17 = num20;
					num16 = num19;
					num15 = num18;
				}
				if (atl != null)
				{
					double num21 = atl[num3];
					num15 = num11 + (num15 - num11) * num21;
					num16 = num12 + (num16 - num12) * num21;
					num17 = num13 + (num17 - num13) * num21;
				}
				double num22 = num15;
				double num23 = num16;
				double num24 = num17;
				if (num8 > 0.0 && !flag)
				{
					double num25;
					double num26;
					double num27;
					if (part == RoadPart.Asphalt || mk.KerbsFollow)
					{
						(num25, num26, num27) = Mark(mk.Yellow, num5, num6, num7, st.YellowMean);
					}
					else
					{
						double num20 = num6;
						double num19 = num7;
						num27 = num19;
						num26 = num20;
						num25 = num5;
					}
					num22 += (num25 - num22) * num8;
					num23 += (num26 - num23) * num8;
					num24 += (num27 - num24) * num8;
				}
				if (num9 > 0.0 && !flag2)
				{
					(double R, double G, double B) tuple3 = Mark(mk.White, num5, num6, num7, st.WhiteMean);
					double item = tuple3.R;
					double item2 = tuple3.G;
					double item3 = tuple3.B;
					num22 += (item - num22) * num9;
					num23 += (item2 - num23) * num9;
					num24 += (item3 - num24) * num9;
				}
				if (num10 > 0.0)
				{
					num22 += (num5 - num22) * num10;
					num23 += (num6 - num23) * num10;
					num24 += (num7 - num24) * num10;
				}
				array[num4] = ToByte(num22);
				array[num4 + 1] = ToByte(num23);
				array[num4 + 2] = ToByte(num24);
			}
		}
		return array;
	}

	private static double[] LowPass(byte[] src, int w, int h, double[]? yel, double[]? whi, double[]? red, double mean, double[]? atl = null)
	{
		int num = Math.Max(1, Math.Min(w, h) / 32);
		int num2 = w + 1;
		double[] array = new double[num2 * (h + 1)];
		double[] array2 = new double[num2 * (h + 1)];
		for (int i = 0; i < h; i++)
		{
			for (int j = 0; j < w; j++)
			{
				int num3 = i * w + j;
				int num4 = num3 * 4;
				double num5 = ((src[num4 + 3] < 128) ? 0.0 : (1.0 - Math.Min(1.0, ((yel != null) ? yel[num3] : 0.0) + ((whi != null) ? whi[num3] : 0.0) + ((red != null) ? red[num3] : 0.0))));
				if (atl != null)
				{
					num5 *= atl[num3];
				}
				double num6 = Luma((double)(int)src[num4] / 255.0, (double)(int)src[num4 + 1] / 255.0, (double)(int)src[num4 + 2] / 255.0);
				int num7 = (i + 1) * num2 + j + 1;
				array[num7] = num6 * num5 + array[num7 - num2] + array[num7 - 1] - array[num7 - num2 - 1];
				array2[num7] = num5 + array2[num7 - num2] + array2[num7 - 1] - array2[num7 - num2 - 1];
			}
		}
		double[] array3 = new double[w * h];
		for (int k = 0; k < h; k++)
		{
			int num8 = Math.Max(0, k - num);
			int num9 = Math.Min(h, k + num + 1);
			for (int l = 0; l < w; l++)
			{
				int num10 = Math.Max(0, l - num);
				int num11 = Math.Min(w, l + num + 1);
				double num12 = array[num9 * num2 + num11] - array[num8 * num2 + num11] - array[num9 * num2 + num10] + array[num8 * num2 + num10];
				double num13 = array2[num9 * num2 + num11] - array2[num8 * num2 + num11] - array2[num9 * num2 + num10] + array2[num8 * num2 + num10];
				array3[k * w + l] = ((num13 > 1E-09) ? (num12 / num13) : mean);
			}
		}
		return array3;
	}

	private static (double R, double G, double B) Paint(SheetLook sl, double r, double g, double b, double mean, double u, double v, double low)
	{
		(double R, double G, double B) tuple = sl.Target(u, v);
		double item = tuple.R;
		double item2 = tuple.G;
		double item3 = tuple.B;
		double num = Luma(r, g, b) - sl.Clean * (low - mean);
		double num2 = (num - mean) / mean;
		double num3 = sl.Shading * (num - mean);
		double num4 = item + num3;
		double num5 = item2 + num3;
		double num6 = item3 + num3;
		double num7 = Math.Clamp(0.0 - num2, 0.0, 1.0) * sl.Wear;
		num4 += (r - num4) * num7;
		num5 += (g - num5) * num7;
		num6 += (b - num6) * num7;
		double num8 = 1.0 + sl.Contrast;
		num4 = (num4 - 0.5) * num8 + 0.5 + sl.Bright * 0.4;
		num5 = (num5 - 0.5) * num8 + 0.5 + sl.Bright * 0.4;
		num6 = (num6 - 0.5) * num8 + 0.5 + sl.Bright * 0.4;
		return (R: num4, G: num5, B: num6);
	}

	private static (double R, double G, double B) Mark(RoadMarkingLook m, double r, double g, double b, double classMean)
	{
		double num = 1.0 + Math.Clamp(m.Brightness, -100.0, 100.0) / 100.0;
		if (m.Color == null)
		{
			return (R: r * num, G: g * num, B: b * num);
		}
		(double R, double G, double B) tuple = RoadsLook.ParseColor(m.Color);
		double item = tuple.R;
		double item2 = tuple.G;
		double item3 = tuple.B;
		double num2 = Math.Clamp(Luma(r, g, b) / Math.Max(classMean, 0.02), 0.0, 1.6) * num;
		return (R: item * num2, G: item2 * num2, B: item3 * num2);
	}

	private static byte[] Decal(RoadsTextureCodec.Level L, RoadMarkingsLook mk)
	{
		byte[] rgba = L.Rgba;
		byte[] array = (byte[])rgba.Clone();
		int num = L.Width * L.Height;
		double num2 = 0.0;
		double num3 = 0.0;
		long num4 = 0L;
		long num5 = 0L;
		for (int i = 0; i < num; i++)
		{
			int num6 = i * 4;
			if (rgba[num6 + 3] >= 32)
			{
				double r = (double)(int)rgba[num6] / 255.0;
				double g = (double)(int)rgba[num6 + 1] / 255.0;
				double b = (double)(int)rgba[num6 + 2] / 255.0;
				var (h, s, l) = Hsl(r, g, b);
				if (IsYellow(h, s, l, 0.25))
				{
					num2 += Luma(r, g, b);
					num4++;
				}
				else
				{
					num3 += Luma(r, g, b);
					num5++;
				}
			}
		}
		double num7 = ((num4 > 0) ? (num2 / (double)num4) : 0.6);
		double num8 = ((num5 > 0) ? (num3 / (double)num5) : 0.85);
		for (int j = 0; j < num; j++)
		{
			int num9 = j * 4;
			if (rgba[num9 + 3] != 0)
			{
				double r2 = (double)(int)rgba[num9] / 255.0;
				double g2 = (double)(int)rgba[num9 + 1] / 255.0;
				double b2 = (double)(int)rgba[num9 + 2] / 255.0;
				(double H, double S, double L) tuple2 = Hsl(r2, g2, b2);
				double item = tuple2.H;
				double item2 = tuple2.S;
				double item3 = tuple2.L;
				bool flag = IsYellow(item, item2, item3, 0.25);
				RoadMarkingLook roadMarkingLook = (flag ? mk.Yellow : mk.White);
				if (roadMarkingLook.Hide)
				{
					array[num9 + 3] = 0;
					continue;
				}
				var (v, v2, v3) = Mark(roadMarkingLook, r2, g2, b2, flag ? num7 : num8);
				array[num9] = ToByte(v);
				array[num9 + 1] = ToByte(v2);
				array[num9 + 2] = ToByte(v3);
			}
		}
		return array;
	}

	public static double[] PushPullFill(byte[] rgba, double[] gone, int w, int h)
	{
		int num = w * h;
		List<(double[], double[], int, int)> list = new List<(double[], double[], int, int)>();
		double[] array = new double[num * 3];
		double[] array2 = new double[num];
		for (int i = 0; i < num; i++)
		{
			double num2 = (array2[i] = 1.0 - gone[i]);
			array[i * 3] = (double)(int)rgba[i * 4] / 255.0 * num2;
			array[i * 3 + 1] = (double)(int)rgba[i * 4 + 1] / 255.0 * num2;
			array[i * 3 + 2] = (double)(int)rgba[i * 4 + 2] / 255.0 * num2;
		}
		list.Add((array, array2, w, h));
		while (true)
		{
			if (list[list.Count - 1].Item3 <= 1)
			{
				if (list[list.Count - 1].Item4 <= 1)
				{
					break;
				}
			}
			(double[], double[], int, int) tuple = list[list.Count - 1];
			double[] item = tuple.Item1;
			double[] item2 = tuple.Item2;
			int item3 = tuple.Item3;
			int item4 = tuple.Item4;
			int num3 = Math.Max(1, item3 / 2);
			int num4 = Math.Max(1, item4 / 2);
			double[] array3 = new double[num3 * num4 * 3];
			double[] array4 = new double[num3 * num4];
			for (int j = 0; j < num4; j++)
			{
				for (int k = 0; k < num3; k++)
				{
					int num5 = j * num3 + k;
					for (int l = 0; l < 2; l++)
					{
						for (int m = 0; m < 2; m++)
						{
							int num6 = Math.Min(item3 - 1, k * 2 + m);
							int num7 = Math.Min(item4 - 1, j * 2 + l) * item3 + num6;
							array4[num5] += item2[num7];
							array3[num5 * 3] += item[num7 * 3];
							array3[num5 * 3 + 1] += item[num7 * 3 + 1];
							array3[num5 * 3 + 2] += item[num7 * 3 + 2];
						}
					}
				}
			}
			for (int n = 0; n < num3 * num4; n++)
			{
				double num8 = array4[n];
				if (num8 > 1.0)
				{
					array3[n * 3] /= num8;
					array3[n * 3 + 1] /= num8;
					array3[n * 3 + 2] /= num8;
					array4[n] = 1.0;
				}
			}
			list.Add((array3, array4, num3, num4));
		}
		for (int num9 = list.Count - 2; num9 >= 0; num9--)
		{
			(double[], double[], int, int) tuple2 = list[num9];
			double[] item5 = tuple2.Item1;
			double[] item6 = tuple2.Item2;
			int item7 = tuple2.Item3;
			int item8 = tuple2.Item4;
			(double[], double[], int, int) tuple3 = list[num9 + 1];
			double[] item9 = tuple3.Item1;
			double[] item10 = tuple3.Item2;
			int item11 = tuple3.Item3;
			int item12 = tuple3.Item4;
			for (int num10 = 0; num10 < item8; num10++)
			{
				for (int num11 = 0; num11 < item7; num11++)
				{
					int num12 = num10 * item7 + num11;
					int num13 = Math.Min(item11 - 1, num11 / 2);
					int num14 = Math.Min(item12 - 1, num10 / 2) * item11 + num13;
					double num15 = 1.0 - item6[num12];
					double num16 = Math.Max(item10[num14], 1E-09);
					double num17 = item9[num14 * 3] / num16;
					double num18 = item9[num14 * 3 + 1] / num16;
					double num19 = item9[num14 * 3 + 2] / num16;
					item5[num12 * 3] += num17 * num15;
					item5[num12 * 3 + 1] += num18 * num15;
					item5[num12 * 3 + 2] += num19 * num15;
					item6[num12] = 1.0;
				}
			}
		}
		return list[0].Item1;
	}

	public static byte ToByte(double v)
	{
		double num = v * 255.0;
		if (!(num > 0.0))
		{
			return 0;
		}
		if (num >= 255.0)
		{
			return byte.MaxValue;
		}
		return (byte)Math.Round(num, MidpointRounding.ToEven);
	}
}
