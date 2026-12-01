using System;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxHitLayer
{
	public double Size { get; set; } = 1.0;

	public double Count { get; set; } = 1.0;

	public double Life { get; set; } = 1.0;

	public double Spread { get; set; } = 1.0;

	public double Lift { get; set; }

	public string? Colour { get; set; }

	public string Place { get; set; } = "donor";

	public double Opacity { get; set; } = 1.0;

	public double? Reach { get; set; }

	public bool ParamsNeutral
	{
		get
		{
			if (Math.Abs(Size - 1.0) < 1E-09 && Math.Abs(Count - 1.0) < 1E-09 && Math.Abs(Life - 1.0) < 1E-09 && Math.Abs(Spread - 1.0) < 1E-09 && Math.Abs(Lift) < 1E-09 && Colour == null && Math.Abs(Opacity - 1.0) < 1E-09)
			{
				return !Reach.HasValue;
			}
			return false;
		}
	}

	public bool IsNeutral
	{
		get
		{
			if (ParamsNeutral)
			{
				return Place == "donor";
			}
			return false;
		}
	}

	public bool CoreCompatible
	{
		get
		{
			if (Math.Abs(Opacity - 1.0) < 1E-09)
			{
				return !Reach.HasValue;
			}
			return false;
		}
	}

	public FxHitLayer Copy()
	{
		return (FxHitLayer)MemberwiseClone();
	}
}
