using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegSwapJson
{
	[JsonPropertyName("key")]
	public string Key { get; set; } = "";

	[JsonPropertyName("district")]
	public string? District { get; set; }
}
