using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Mapping;

public sealed class LampBase
{
	[JsonPropertyName("pack")]
	public string Pack { get; set; } = "";

	[JsonPropertyName("name")]
	public string? Name { get; set; }
}
