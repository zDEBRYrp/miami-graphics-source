using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegLocationJson
{
	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("centre")]
	public float[] Centre { get; set; } = new float[3];

	[JsonPropertyName("radius")]
	public float Radius { get; set; }
}
