using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Gunsmith;

public sealed class GlassTex
{
	[JsonPropertyName("opacity")]
	public float Opacity { get; set; } = 0.4f;

	[JsonPropertyName("color")]
	public string Color { get; set; } = "#7fdfff";
}
