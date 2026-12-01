using System;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public sealed class GrassReference
{
	private double _sumY;

	private double _sumCb;

	private double _sumCr;

	private const double Dark = 0.04;

	public double Weight { get; private set; }

	public void Add(double r, double g, double b, double w = 1.0)
	{
		if (!(w <= 0.0))
		{
			var (num, num2, num3) = GrassColour.ToYcc(r, g, b);
			Weight += w;
			_sumY += num * w;
			_sumCb += num2 * w;
			_sumCr += num3 * w;
		}
	}

	public VegGrassRef? Result()
	{
		if (Weight <= 0.0)
		{
			return null;
		}
		double num = _sumY / Weight;
		double num2 = _sumCb / Weight;
		double num3 = _sumCr / Weight;
		return new VegGrassRef(num, Math.Atan2(num3, num2), Math.Max(0.02, VegMath.Hypot(num2, num3) / Math.Max(num, 0.04)));
	}
}
