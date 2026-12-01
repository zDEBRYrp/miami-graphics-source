using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaCopy
{
	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("src")]
	public string Src { get; set; } = "";

	[JsonPropertyName("offset")]
	public ArenaOffset Offset { get; set; } = new ArenaOffset();
}
