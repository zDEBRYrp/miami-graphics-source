using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaStickerFrame
{
	[JsonPropertyName("style")]
	public string Style { get; set; } = "black";

	[JsonPropertyName("width")]
	public double Width { get; set; }

	[JsonPropertyName("mesh")]
	public string? Mesh { get; set; }

	[JsonPropertyName("tex")]
	public string? Tex { get; set; }
}
