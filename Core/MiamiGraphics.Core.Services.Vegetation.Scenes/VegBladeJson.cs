using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegBladeJson
{
	[JsonPropertyName("model")]
	public string Model { get; set; } = "";

	[JsonPropertyName("sheet")]
	public double[] Sheet { get; set; } = new double[3];

	[JsonPropertyName("mean")]
	public double[] Mean { get; set; } = new double[3];
}
