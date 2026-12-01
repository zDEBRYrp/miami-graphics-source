using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services;

public sealed class CaptZonesLook
{
	[JsonPropertyName("colour")]
	public string? Colour { get; set; }

	[JsonPropertyName("opacity")]
	public double? Opacity { get; set; }

	[JsonPropertyName("glow")]
	public double? Glow { get; set; }

	[JsonPropertyName("zones")]
	public Dictionary<string, CaptZoneOwnLook>? Zones { get; set; }
}
