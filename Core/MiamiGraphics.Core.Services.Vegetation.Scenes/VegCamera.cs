using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegCamera
{
	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("pos")]
	public float[] Pos { get; set; } = new float[3];

	[JsonPropertyName("target")]
	public float[] Target { get; set; } = new float[3];
}
