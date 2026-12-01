using System;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxMuzzleSmoke
{
	public string Mode { get; set; } = "game";

	public string? Colour { get; set; }

	public double Count { get; set; } = 1.0;

	public double Speed { get; set; } = 1.0;

	public double Inc { get; set; } = 1.0;

	public bool Tuned
	{
		get
		{
			if (Colour == null && !(Math.Abs(Count - 1.0) > 1E-09))
			{
				return Math.Abs(Speed - 1.0) > 1E-09;
			}
			return true;
		}
	}
}
