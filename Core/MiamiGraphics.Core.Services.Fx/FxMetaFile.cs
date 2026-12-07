namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxMetaFile
{
	public string Path { get; set; } = "";

	public string Text { get; set; } = "";

	public bool InUpdate { get; set; }

	public string? Pack { get; set; }

	public string Source { get; set; } = "";

	public bool Registered { get; set; }
}
