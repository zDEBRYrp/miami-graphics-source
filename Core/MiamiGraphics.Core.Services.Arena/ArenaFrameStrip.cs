using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaFrameStrip
{
	[JsonPropertyName("strip")]
	public double Strip { get; set; }

	[JsonPropertyName("color")]
	public string? Color { get; set; }
}
