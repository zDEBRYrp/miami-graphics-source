using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegFlowerJson
{
	[JsonPropertyName("model")]
	public string Model { get; set; } = "";

	[JsonPropertyName("scale")]
	public float[]? Scale { get; set; }

	[JsonPropertyName("tint")]
	public int[]? Tint { get; set; }
}
