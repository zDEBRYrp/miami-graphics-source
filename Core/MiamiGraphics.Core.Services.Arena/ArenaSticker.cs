using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaSticker
{
	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("name")]
	public string Name { get; set; } = "";

	[JsonPropertyName("kind")]
	public string Kind { get; set; } = "image";

	[JsonPropertyName("image")]
	public string? Image { get; set; }

	[JsonPropertyName("src")]
	public string? Src { get; set; }

	[JsonPropertyName("at")]
	public double[] At { get; set; } = new double[3];

	[JsonPropertyName("n")]
	public double[]? N { get; set; }

	[JsonPropertyName("up")]
	public double[]? Up { get; set; }

	[JsonPropertyName("w")]
	public double W { get; set; }

	[JsonPropertyName("h")]
	public double H { get; set; }

	[JsonPropertyName("text")]
	public ArenaStickerText? Text { get; set; }

	[JsonPropertyName("mesh")]
	public string? Mesh { get; set; }

	[JsonPropertyName("host")]
	public string? Host { get; set; }

	[JsonPropertyName("color")]
	public ArenaModelColor? Color { get; set; }

	[JsonPropertyName("base")]
	public string? Base { get; set; }

	[JsonPropertyName("frame")]
	public ArenaStickerFrame? Frame { get; set; }

	[JsonPropertyName("stack")]
	public string? Stack { get; set; }

	[JsonPropertyName("only")]
	public string? Only { get; set; }
}
