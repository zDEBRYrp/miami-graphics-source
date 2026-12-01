using System;
using System.Collections.Generic;
using System.Numerics;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public static class GrassEdits
{
	private static uint Fmix32(uint h)
	{
		h = (h ^ (h >> 16)) * 2246822507u;
		h = (h ^ (h >> 13)) * 3266489909u;
		return h ^ (h >> 16);
	}

	public static bool KeepInstance(uint archetypeHash, ushort x, ushort y, ushort z, double share)
	{
		if (share >= 1.0)
		{
			return true;
		}
		if (share <= 0.0)
		{
			return false;
		}
		return (double)(Fmix32(Fmix32(Fmix32(Fmix32(0x811C9DC5u ^ archetypeHash) ^ (uint)(x * -1640531535)) ^ (uint)(y * -2048144777)) ^ (uint)(z * -1028477379)) >> 8) / 16777216.0 < share;
	}

	public static Vector3 ScaleRangeFor(Vector3 scaleRange, int heightPct)
	{
		var (x, y, z) = ScaleRangeFor(scaleRange.X, scaleRange.Y, scaleRange.Z, heightPct);
		return new Vector3(x, y, z);
	}

	public static (float Min, float Max, float Z) ScaleRangeFor(float min, float max, float z, int heightPct)
	{
		double num = (double)heightPct / 100.0;
		return (Min: (float)((double)min * num), Max: (float)((double)max * num), Z: z);
	}

	public static (uint LodDist, float FadeStart, float FadeRange) ReachFor(uint lodDist, float fadeStart, float fadeRange, int reachPct)
	{
		double num = (double)reachPct / 100.0;
		double num2 = Math.Max(1.0, VegMath.Round((double)lodDist * num));
		return (LodDist: (uint)num2, FadeStart: (float)Math.Min((double)fadeStart * num, num2), FadeRange: fadeRange);
	}

	public static double[] FlowerTintMultiplier(IReadOnlyList<byte> tint, IReadOnlyList<double> sums, int count)
	{
		double[] array = new double[3];
		for (int i = 0; i < 3; i++)
		{
			array[i] = Math.Min(2.0, Math.Max(0.5, (double)(int)tint[i] / Math.Max(1.0, sums[i] / (double)count)));
		}
		return array;
	}

	public static byte ApplyTint(byte value, double factor)
	{
		return (byte)Math.Min(255.0, VegMath.Round((double)(int)value * factor));
	}
}
