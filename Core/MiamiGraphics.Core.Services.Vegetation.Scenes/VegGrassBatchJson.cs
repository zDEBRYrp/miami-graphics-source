using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegGrassBatchJson
{
	[JsonPropertyName("ymap")]
	public string Ymap { get; set; } = "";

	[JsonPropertyName("district")]
	public string? District { get; set; }

	[JsonPropertyName("archetype")]
	public object Archetype { get; set; } = "";

	[JsonPropertyName("model")]
	public string Model { get; set; } = "";

	[JsonPropertyName("min")]
	public float[] Min { get; set; } = new float[3];

	[JsonPropertyName("max")]
	public float[] Max { get; set; } = new float[3];

	[JsonPropertyName("scaleRange")]
	public float[] ScaleRange { get; set; } = new float[3];

	[JsonPropertyName("lodDist")]
	public uint LodDist { get; set; }

	[JsonPropertyName("fadeStart")]
	public float FadeStart { get; set; }

	[JsonPropertyName("fadeRange")]
	public float FadeRange { get; set; }

	[JsonPropertyName("offset")]
	public long Offset { get; set; }

	[JsonPropertyName("count")]
	public int Count { get; set; }

	[JsonPropertyName("orient")]
	public float? Orient { get; set; }
}
