using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaOffset
{
	[JsonPropertyName("p")]
	public double[] P { get; set; } = new double[3];

	[JsonPropertyName("r")]
	public double[] R { get; set; } = new double[4] { 0.0, 0.0, 0.0, 1.0 };

	[JsonPropertyName("s")]
	public double[] S { get; set; } = new double[3] { 1.0, 1.0, 1.0 };
}
