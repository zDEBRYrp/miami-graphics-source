using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegLocationFile
{
	[JsonPropertyName("n")]
	public string Name { get; set; } = "";

	[JsonPropertyName("at")]
	public string? At { get; set; }

	[JsonPropertyName("r")]
	public string Role { get; set; } = "";

	[JsonPropertyName("sz")]
	public long Size { get; set; }
}
