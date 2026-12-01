using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxScreenHitsPart
{
	public string Mode { get; set; } = "game";

	public FxHitsCustom? Custom { get; set; }

	public FxBloodDonor? Donor { get; set; }

	public SortedDictionary<string, double>? Keys { get; set; }

	public string? Texture { get; set; }
}
