using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Gunsmith;

public sealed class GlowTex
{
	[JsonPropertyName("mode")]
	[JsonConverter(typeof(GlowModeJson))]
	public GlowMode Mode { get; set; } = GlowMode.Always;

	[JsonPropertyName("intensity")]
	public float Intensity { get; set; } = 2f;
}
