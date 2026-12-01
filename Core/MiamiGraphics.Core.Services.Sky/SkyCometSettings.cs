using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Sky;

public sealed class SkyCometSettings
{
	public const string DefaultColour = "#bfe3ff";

	public const double DefaultAzimuth = 300.0;

	public static readonly int[] NightHours = new int[8] { 21, 22, 23, 0, 1, 2, 3, 4 };

	[JsonPropertyName("on")]
	public bool On { get; set; }

	[JsonPropertyName("colour")]
	public string? Colour { get; set; } = "#bfe3ff";

	[JsonPropertyName("tail")]
	public double Tail { get; set; } = 1.0;

	[JsonPropertyName("brightness")]
	public double Brightness { get; set; } = 1.0;

	[JsonPropertyName("azimuth")]
	public double Azimuth { get; set; } = 300.0;
}
