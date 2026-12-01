using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaMove
{
	[JsonPropertyName("key")]
	public string Key { get; set; } = "";

	[JsonPropertyName("offset")]
	public ArenaOffset Offset { get; set; } = new ArenaOffset();
}
