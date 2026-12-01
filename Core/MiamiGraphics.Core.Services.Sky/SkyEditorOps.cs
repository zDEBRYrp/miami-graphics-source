using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MiamiGraphics.Core.Services.Sky;

public static class SkyEditorOps
{
	public static double[] TintMul(string hex)
	{
		int num = int.Parse(hex.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		double[] source = new double[3]
		{
			(double)((num >> 16) & 0xFF) / 255.0,
			(double)((num >> 8) & 0xFF) / 255.0,
			(double)(num & 0xFF) / 255.0
		};
		double m = Math.Max(0.001, source.Max());
		return source.Select((double x) => Math.Round(x / m, 4)).ToArray();
	}

	private static TimecycleEditApplier.Op Mul(string var, double k)
	{
		return new TimecycleEditApplier.Op(new string[1] { var }, "mul", Enumerable.Repeat(k, 13).ToArray());
	}

	private static IEnumerable<TimecycleEditApplier.Op> Tint(string baseVar, string? hex)
	{
		if (hex == null)
		{
			yield break;
		}
		double[] m = TintMul(hex);
		for (int i = 0; i < 3; i++)
		{
			if (Math.Abs(m[i] - 1.0) > 1E-06)
			{
				yield return Mul($"{baseVar}_{"rgb"[i]}", m[i]);
			}
		}
	}

	public static List<TimecycleEditApplier.Op> For(SkyEditorSettings s)
	{
		List<TimecycleEditApplier.Op> list = new List<TimecycleEditApplier.Op>();
		if (Math.Abs(s.Clouds.Density - 1.0) > 1E-06)
		{
			list.Add(Mul("sky_cloud_density_mult", s.Clouds.Density));
		}
		list.AddRange(Tint("sky_cloud_mid_col", s.Clouds.DomeTint));
		list.AddRange(Tint("sky_cloud_base_col", s.Clouds.DomeTint));
		if (Math.Abs(s.Moon.Size - 1.0) > 1E-06)
		{
			list.Add(Mul("sky_moon_disc_size", s.Moon.Size));
		}
		list.AddRange(Tint("sky_moon_col", s.Moon.Tint));
		if (Math.Abs(s.Moon.Brightness - 1.0) > 1E-06)
		{
			list.Add(Mul("sky_moon_iten", s.Moon.Brightness));
		}
		return list;
	}
}
