using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegNursery
{
	[JsonPropertyName("trees")]
	public List<VegNurseryTree> Trees { get; set; } = new List<VegNurseryTree>();

	[JsonPropertyName("bush")]
	public string? Bush { get; set; }

	[JsonPropertyName("hedge")]
	public string? Hedge { get; set; }

	[JsonPropertyName("lawnFile")]
	public string? LawnFile { get; set; }

	[JsonPropertyName("lawnTexture")]
	public string? LawnTexture { get; set; }

	[JsonPropertyName("grass")]
	public List<string> Grass { get; set; } = new List<string>();

	[JsonPropertyName("size")]
	public float Size { get; set; } = 200f;
}
