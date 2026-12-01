using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxFireLook
{
	public double Scale { get; set; } = 1.0;

	public SortedDictionary<string, FxFireLayer> Layers { get; set; } = new SortedDictionary<string, FxFireLayer>(StringComparer.Ordinal);

	public FxBloodDonor? Donor { get; set; }

	public bool Neutral
	{
		get
		{
			if (Math.Abs(Scale - 1.0) < 1E-09 && Layers.Count == 0)
			{
				return Donor == null;
			}
			return false;
		}
	}
}
