using System.Collections.Generic;
using MiamiGraphics.Core.Services.KillFx;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxKillPart
{
	public string Mode { get; set; } = "vanilla";

	public KillFxSpec Spec { get; set; } = new KillFxSpec();

	public int? LabDurationMs { get; set; }

	public int? DurationMs { get; set; }

	public KillFxLines? Fx { get; set; }

	public FxBloodDonor? Donor { get; set; }

	public SortedDictionary<string, string>? Blocks { get; set; }

	public int? EffectiveDurationMs(bool lab)
	{
		int? durationMs = DurationMs;
		if (!durationMs.HasValue)
		{
			if (!lab)
			{
				return null;
			}
			return LabDurationMs;
		}
		return durationMs;
	}
}
