namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxBloodPart
{
	public string Mode { get; set; } = "vanilla";

	public FxBloodDonor? Donor { get; set; }

	public FxHitTune? Tune { get; set; }
}
