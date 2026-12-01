using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaFacade
{
	[JsonPropertyName("sign")]
	public ArenaFacadeSign? Sign { get; set; }

	[JsonPropertyName("letters")]
	public ArenaLawnLetters? Letters { get; set; }
}
