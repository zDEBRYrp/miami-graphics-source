using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaPartEdit
{
	[JsonPropertyName("hidden")]
	public bool Hidden { get; set; }

	[JsonPropertyName("image")]
	public string? Image { get; set; }

	[JsonPropertyName("layers")]
	public List<ArenaPartLayer>? Layers { get; set; }
}
