using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public static class VegetationPaint
{
	public static readonly IReadOnlyList<string> PlantSpriteFiles = new string[3] { "plantsmgr.ytd", "plantsmgr1.ytd", "plantsmgr2.ytd" };

	public static readonly IReadOnlyList<string> PlantFlowerSprites = new string[10] { "txgrass00", "txgrass03", "txgrass04", "txgrass05", "txgrass10", "txgrass12", "txgrass13", "txgrass14", "txgrass15", "txgrass16" };

	private static readonly HashSet<string> FlowerSprites = new HashSet<string>(PlantFlowerSprites, StringComparer.Ordinal);

	private static readonly Regex PlantSprite = new Regex("^txgrass[0-9][0-9](_lod1)?\\z", RegexOptions.CultureInvariant);

	private static readonly Regex OpaqueLeaf = new Regex("_core(_|\\z)", RegexOptions.CultureInvariant);

	public static bool IsPlantSprite(string name)
	{
		return PlantSprite.IsMatch(name.ToLowerInvariant());
	}

	public static bool PlantSpriteIsFlower(string name)
	{
		string text = name.ToLowerInvariant();
		string text2;
		if (!text.EndsWith("_lod1", StringComparison.Ordinal))
		{
			text2 = text;
		}
		else
		{
			string text3 = text;
			text2 = text3.Substring(0, text3.Length - 5);
		}
		string item = text2;
		if (!FlowerSprites.Contains(item))
		{
			return text.Contains("flower", StringComparison.Ordinal);
		}
		return true;
	}

	public static bool IsOpaqueLeaf(string name)
	{
		return OpaqueLeaf.IsMatch(name.ToLowerInvariant());
	}

	public static bool IsTintPalette(string name)
	{
		return name.ToLowerInvariant().EndsWith("_pal", StringComparison.Ordinal);
	}

	private static double SpriteWeight(double h, double s, double l, bool flower)
	{
		double num = GrassColour.GrassWeight(h, s);
		if (!flower || num <= 0.0)
		{
			return num;
		}
		if (h < 70.0 || l > 0.78)
		{
			return 0.0;
		}
		if (!(h < 85.0))
		{
			return num;
		}
		return num * (h - 70.0) / 15.0;
	}

	public static byte[] RecolourPlantSprite(byte[] rgba, string? colour, bool flower = false)
	{
		if (colour == null)
		{
			return rgba;
		}
		VegGrassTarget target = GrassColour.GrassTarget(colour);
		int num = rgba.Length / 4;
		float[] array = new float[num];
		GrassReference grassReference = new GrassReference();
		int num2 = 0;
		int num3 = 0;
		while (num2 < num)
		{
			double r = (double)(int)rgba[num3] / 255.0;
			double g = (double)(int)rgba[num3 + 1] / 255.0;
			double b = (double)(int)rgba[num3 + 2] / 255.0;
			(double H, double S, double L) tuple = VegetationColour.RgbToHsl(r, g, b);
			double item = tuple.H;
			double item2 = tuple.S;
			double item3 = tuple.L;
			double num4 = SpriteWeight(item, item2, item3, flower);
			array[num2] = (float)num4;
			if (rgba[num3 + 3] >= 64)
			{
				grassReference.Add(r, g, b, num4);
			}
			num2++;
			num3 += 4;
		}
		VegGrassRef? vegGrassRef = grassReference.Result();
		if (vegGrassRef.HasValue)
		{
			VegGrassRef valueOrDefault = vegGrassRef.GetValueOrDefault();
			byte[] array2 = (byte[])rgba.Clone();
			bool flag = false;
			int num5 = 0;
			int num6 = 0;
			while (num5 < num)
			{
				double num7 = array[num5];
				if (!(num7 <= 0.0))
				{
					double num8 = (double)(int)rgba[num6] / 255.0;
					double num9 = (double)(int)rgba[num6 + 1] / 255.0;
					double num10 = (double)(int)rgba[num6 + 2] / 255.0;
					var (num11, num12, num13) = GrassColour.ShiftGrass(num8, num9, num10, target, valueOrDefault);
					array2[num6] = VegMath.RoundByte((num8 + (num11 - num8) * num7) * 255.0);
					array2[num6 + 1] = VegMath.RoundByte((num9 + (num12 - num9) * num7) * 255.0);
					array2[num6 + 2] = VegMath.RoundByte((num10 + (num13 - num10) * num7) * 255.0);
					flag |= array2[num6] != rgba[num6] || array2[num6 + 1] != rgba[num6 + 1] || array2[num6 + 2] != rgba[num6 + 2];
				}
				num5++;
				num6 += 4;
			}
			if (!flag)
			{
				return rgba;
			}
			return array2;
		}
		return rgba;
	}

	private static double PaletteWeight(double h, double s)
	{
		if (s < 0.01 || h < 55.0 || h > 185.0)
		{
			return 0.0;
		}
		return ((h < 75.0) ? ((h - 55.0) / 20.0) : ((h > 165.0) ? ((185.0 - h) / 20.0) : 1.0)) * ((s < 0.04) ? ((s - 0.01) / 0.03) : 1.0);
	}

	public static byte[] NeutralisePalette(byte[] rgba, bool all = false)
	{
		byte[] array = (byte[])rgba.Clone();
		bool flag = false;
		for (int i = 0; i + 3 < rgba.Length; i += 4)
		{
			double num = (double)(int)rgba[i] / 255.0;
			double num2 = (double)(int)rgba[i + 1] / 255.0;
			double num3 = (double)(int)rgba[i + 2] / 255.0;
			(double H, double S, double L) tuple = VegetationColour.RgbToHsl(num, num2, num3);
			double item = tuple.H;
			double item2 = tuple.S;
			double num4 = (all ? 1.0 : PaletteWeight(item, item2));
			if (!(num4 <= 0.0))
			{
				double num5 = 0.299 * num + 0.587 * num2 + 0.114 * num3;
				array[i] = VegMath.RoundByte((num + (num5 - num) * num4) * 255.0);
				array[i + 1] = VegMath.RoundByte((num2 + (num5 - num2) * num4) * 255.0);
				array[i + 2] = VegMath.RoundByte((num3 + (num5 - num3) * num4) * 255.0);
				flag |= array[i] != rgba[i] || array[i + 1] != rgba[i + 1] || array[i + 2] != rgba[i + 2];
			}
		}
		if (!flag)
		{
			return rgba;
		}
		return array;
	}

	public static byte[] NeutralisePalette(byte[] rgba, int width, int height, bool onlyGreen)
	{
		if (rgba.Length < width * height * 4)
		{
			throw new ArgumentException("Палитра короче своего размера.", "rgba");
		}
		return NeutralisePalette(rgba, !onlyGreen);
	}
}
