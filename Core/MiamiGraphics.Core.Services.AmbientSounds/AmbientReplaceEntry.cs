namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed class AmbientReplaceEntry
{
	public string Channel { get; set; } = "";

	public string Name { get; set; } = "";

	public string File { get; set; } = "";

	public int DurationMs { get; set; }

	public bool Trimmed { get; set; }
}
