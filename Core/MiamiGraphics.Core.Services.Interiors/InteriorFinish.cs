using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Interiors;

public sealed class InteriorFinish
{
	[JsonPropertyName("mode")]
	public string Mode { get; set; } = "tint";

	[JsonPropertyName("color")]
	public string Color { get; set; } = "";
}
