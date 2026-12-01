using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaSignLetters
{
	[JsonPropertyName("text")]
	public string? Text { get; set; }

	[JsonPropertyName("font")]
	public string? Font { get; set; }

	[JsonPropertyName("parts")]
	public List<ArenaSignPart>? Parts { get; set; }
}
