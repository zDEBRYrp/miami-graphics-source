using System;

namespace MiamiGraphics.Core.Services;

public sealed record WheelSmokePart(string? Colour = null, double Density = 100.0)
{
	public bool IsStock
	{
		get
		{
			if (Colour == null)
			{
				return Math.Abs(Density - 100.0) < 0.05;
			}
			return false;
		}
	}

	public static readonly WheelSmokePart Stock = new WheelSmokePart();
}
