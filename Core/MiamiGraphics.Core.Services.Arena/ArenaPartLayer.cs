using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaPartLayer
{
	[JsonPropertyName("image")]
	public string? Image { get; set; }
}
