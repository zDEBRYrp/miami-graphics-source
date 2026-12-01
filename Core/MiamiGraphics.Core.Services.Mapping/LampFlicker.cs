using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Mapping;

public sealed class LampFlicker
{
	[JsonPropertyName("level")]
	public string? Level { get; set; } = "few";

	[JsonPropertyName("kind")]
	public string? Kind { get; set; } = "electric";
}
