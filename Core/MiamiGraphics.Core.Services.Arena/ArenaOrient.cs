using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaOrient
{
	[JsonPropertyName("rot")]
	public bool Rot { get; set; }

	[JsonPropertyName("flipU")]
	public bool FlipU { get; set; }

	[JsonPropertyName("flipV")]
	public bool FlipV { get; set; }
}
