namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxMetaFile
{
	public string Path { get; init; } = "";

	public string Text { get; set; } = "";

	public bool InUpdate { get; init; }

	public string? Pack { get; init; }

	public string Source { get; init; } = "";

	public bool Registered { get; init; }
}
