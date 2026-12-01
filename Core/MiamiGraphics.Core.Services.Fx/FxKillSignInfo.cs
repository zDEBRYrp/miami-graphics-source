namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxKillSignInfo
{
	public string Id { get; init; } = "";

	public int Width { get; init; }

	public int Height { get; init; }

	public int Frames { get; init; }

	public int DurationMs { get; init; }

	public string Preview { get; init; } = "";

	public int WeightKb { get; init; }
}
