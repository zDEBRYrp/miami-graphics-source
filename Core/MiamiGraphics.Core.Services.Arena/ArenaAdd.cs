using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaAdd
{
	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("name")]
	public string Name { get; set; } = "";

	[JsonPropertyName("label")]
	public string? Label { get; set; }

	[JsonPropertyName("mesh")]
	public string Mesh { get; set; } = "";

	[JsonPropertyName("textures")]
	public List<string> Textures { get; set; } = new List<string>();

	[JsonPropertyName("at")]
	public double[] At { get; set; } = new double[3];

	[JsonPropertyName("offset")]
	public ArenaOffset Offset { get; set; } = new ArenaOffset();

	[JsonPropertyName("color")]
	public ArenaModelColor? Color { get; set; }

	[JsonPropertyName("srcTextures")]
	public List<string>? SrcTextures { get; set; }

	[JsonIgnore]
	public bool Decal { get; set; }

	[JsonIgnore]
	public double[]? Probe { get; set; }

	[JsonIgnore]
	public List<ArenaAdd>? Layers { get; set; }
}
