using System;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxFireLayer
{
	public string? Colour { get; set; }

	public double Brightness { get; set; } = 1.0;

	public double Size { get; set; } = 1.0;

	public double Count { get; set; } = 1.0;

	public double Life { get; set; } = 1.0;

	public bool Neutral
	{
		get
		{
			if (Colour == null && Math.Abs(Brightness - 1.0) < 1E-09 && Math.Abs(Size - 1.0) < 1E-09 && Math.Abs(Count - 1.0) < 1E-09)
			{
				return Math.Abs(Life - 1.0) < 1E-09;
			}
			return false;
		}
	}
}
