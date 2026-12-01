using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaReplace
{
	[JsonPropertyName("arch")]
	public string Arch { get; set; } = "";

	[JsonPropertyName("name")]
	public string Name { get; set; } = "";

	[JsonPropertyName("keys")]
	public List<string> Keys { get; set; } = new List<string>();

	[JsonPropertyName("mesh")]
	public string Mesh { get; set; } = "";

	[JsonPropertyName("textures")]
	public List<string> Textures { get; set; } = new List<string>();

	[JsonPropertyName("offset")]
	public ArenaOffset Offset { get; set; } = new ArenaOffset();

	[JsonPropertyName("color")]
	public ArenaModelColor? Color { get; set; }

	[JsonPropertyName("srcTextures")]
	public List<string>? SrcTextures { get; set; }
}
