using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegRefJson
{
	[JsonPropertyName("y")]
	public double Y { get; set; }

	[JsonPropertyName("angle")]
	public double Angle { get; set; }

	[JsonPropertyName("sat")]
	public double Sat { get; set; }
}
