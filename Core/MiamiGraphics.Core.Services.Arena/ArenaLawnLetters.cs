using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaLawnLetters
{
	[JsonPropertyName("mode")]
	public string Mode { get; set; } = "text";

	[JsonPropertyName("text")]
	public string? Text { get; set; }

	[JsonPropertyName("font")]
	public string? Font { get; set; }

	[JsonPropertyName("color")]
	public string? Color { get; set; }

	[JsonPropertyName("mesh")]
	public string? Mesh { get; set; }

	[JsonPropertyName("posts")]
	public string? Posts { get; set; }
}
