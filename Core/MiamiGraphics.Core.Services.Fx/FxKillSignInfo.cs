namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxKillSignInfo
{
	public string Id { get; set; } = "";

	public int Width { get; set; }

	public int Height { get; set; }

	public int Frames { get; set; }

	public int DurationMs { get; set; }

	public string Preview { get; set; } = "";

	public int WeightKb { get; set; }
}
