using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaTextEdit
{
	[JsonPropertyName("text")]
	public string Text { get; set; } = "";

	[JsonPropertyName("font")]
	public string? Font { get; set; }

	[JsonPropertyName("mesh")]
	public string? Mesh { get; set; }
}
