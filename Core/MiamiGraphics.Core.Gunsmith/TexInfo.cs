using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Gunsmith;

public sealed class TexInfo
{
	[JsonPropertyName("name")]
	public string Name { get; set; }

	[JsonPropertyName("width")]
	public int Width { get; set; }

	[JsonPropertyName("height")]
	public int Height { get; set; }

	[JsonPropertyName("format")]
	public string Format { get; set; }

	[JsonPropertyName("mips")]
	public int Mips { get; set; }

	[JsonPropertyName("source")]
	public string Source { get; set; }
}
