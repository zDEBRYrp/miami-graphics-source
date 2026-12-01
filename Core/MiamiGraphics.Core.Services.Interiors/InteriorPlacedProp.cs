using System;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Interiors;

public sealed class InteriorPlacedProp
{
	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("a")]
	public string A { get; set; } = "";

	[JsonPropertyName("p")]
	public double[] P { get; set; } = Array.Empty<double>();

	[JsonPropertyName("yaw")]
	public double Yaw { get; set; }
}
