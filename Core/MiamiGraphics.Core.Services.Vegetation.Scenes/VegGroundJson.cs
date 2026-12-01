using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegGroundJson
{
	[JsonPropertyName("key")]
	public string Key { get; set; } = "";

	[JsonPropertyName("size")]
	public float Size { get; set; }
}
