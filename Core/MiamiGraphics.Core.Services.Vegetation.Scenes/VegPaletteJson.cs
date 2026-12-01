using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegPaletteJson
{
	[JsonPropertyName("role")]
	public string Role { get; set; } = "none";

	[JsonPropertyName("species")]
	public string? Species { get; set; }

	[JsonPropertyName("district")]
	public string? District { get; set; }

	[JsonPropertyName("cover")]
	public bool? Cover { get; set; }
}
