using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaModelColor
{
	[JsonPropertyName("mode")]
	public string Mode { get; set; } = "tint";

	[JsonPropertyName("color")]
	public string Color { get; set; } = "#ffffff";
}
