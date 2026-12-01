using System.Collections.Generic;
using System.Text.Json.Serialization;
using MiamiGraphics.Core.Services.Arena;

namespace MiamiGraphics.Core.Services.Mapping;

public sealed class LampModel
{
	[JsonPropertyName("target")]
	public string Target { get; set; } = "";

	[JsonPropertyName("mesh")]
	public string Mesh { get; set; } = "";

	[JsonPropertyName("textures")]
	public List<string> Textures { get; set; } = new List<string>();

	[JsonPropertyName("offset")]
	public ArenaOffset Offset { get; set; } = new ArenaOffset();
}
