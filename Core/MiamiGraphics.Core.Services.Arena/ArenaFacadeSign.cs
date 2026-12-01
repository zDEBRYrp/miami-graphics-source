using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaFacadeSign
{
	[JsonPropertyName("mode")]
	public string Mode { get; set; } = "text";

	[JsonPropertyName("line1")]
	public string? Line1 { get; set; }

	[JsonPropertyName("line2")]
	public string? Line2 { get; set; }

	[JsonPropertyName("font")]
	public string? Font { get; set; }

	[JsonPropertyName("color1")]
	public string? Color1 { get; set; }

	[JsonPropertyName("color2")]
	public string? Color2 { get; set; }

	[JsonPropertyName("glow")]
	public bool Glow { get; set; } = true;

	[JsonPropertyName("mesh")]
	public string? Mesh { get; set; }

	[JsonPropertyName("mesh2")]
	public string? Mesh2 { get; set; }
}
