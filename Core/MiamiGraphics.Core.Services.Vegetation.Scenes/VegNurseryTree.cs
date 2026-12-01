using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegNurseryTree
{
	[JsonPropertyName("kind")]
	public string Kind { get; set; } = "";

	[JsonPropertyName("species")]
	public string Species { get; set; } = "";

	[JsonPropertyName("model")]
	public string Model { get; set; } = "";
}
