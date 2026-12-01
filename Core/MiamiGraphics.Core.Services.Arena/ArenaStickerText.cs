using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaStickerText
{
	[JsonPropertyName("text")]
	public string Text { get; set; } = "";

	[JsonPropertyName("font")]
	public string? Font { get; set; }

	[JsonPropertyName("color")]
	public string? Color { get; set; }

	[JsonPropertyName("outline")]
	public double? Outline { get; set; }

	[JsonPropertyName("outlineColor")]
	public string? OutlineColor { get; set; }

	[JsonPropertyName("pw")]
	public double Pw { get; set; }

	[JsonPropertyName("ph")]
	public double Ph { get; set; }
}
