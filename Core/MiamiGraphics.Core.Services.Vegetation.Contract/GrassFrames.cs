using System;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public static class GrassFrames
{
	public static readonly GrassFrame All = FromBox(-4100.0, -4100.0, 4700.0, 8300.0);

	public static readonly GrassFrame RefCountry = new GrassFrame(-3500.0, 400.0, 4100.0, 7700.0, 1700.0, 3720.0, 5200.0);

	public static readonly GrassFrame RefCity = new GrassFrame(-2700.0, -3600.0, 1700.0, 900.0, 220.0, -880.0, 3200.0);

	public static GrassFrame FromBox(double west, double south, double east, double north, double? centreX = null, double? centreY = null)
	{
		double num = centreX ?? ((west + east) / 2.0);
		double num2 = centreY ?? ((south + north) / 2.0);
		double radius = Math.Max(Math.Max(VegMath.Hypot(west - num, south - num2), VegMath.Hypot(east - num, south - num2)), Math.Max(VegMath.Hypot(west - num, north - num2), VegMath.Hypot(east - num, north - num2)));
		return new GrassFrame(west, south, east, north, num, num2, radius);
	}
}
