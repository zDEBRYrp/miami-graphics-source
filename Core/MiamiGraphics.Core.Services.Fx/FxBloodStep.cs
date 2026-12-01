using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxBloodStep
{
	public string WorkDir { get; init; } = "";

	public DiffManifest Manifest { get; init; } = new DiffManifest();

	public string GtaRoot { get; init; } = "";

	public string Mode { get; init; } = "";

	public FxBloodDonor? Donor { get; init; }

	public string? OriginalCorePath { get; init; }

	public string? OriginalBloodFxPath { get; init; }
}
