namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxMuzzleLight
{
	public string Mode { get; set; } = "game";

	public string? Colour { get; set; }

	public double Intensity { get; set; } = 1.0;

	public double Range { get; set; } = 1.0;
}
