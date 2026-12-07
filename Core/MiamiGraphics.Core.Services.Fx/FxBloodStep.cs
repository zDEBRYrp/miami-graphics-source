using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxBloodStep
{
	public string WorkDir { get; set; } = "";

	public DiffManifest Manifest { get; set; } = new DiffManifest();

	public string GtaRoot { get; set; } = "";

	public string Mode { get; set; } = "";

	public FxBloodDonor? Donor { get; set; }

	public string? OriginalCorePath { get; set; }

	public string? OriginalBloodFxPath { get; set; }
}
