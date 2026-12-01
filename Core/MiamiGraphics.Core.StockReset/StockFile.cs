using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.StockReset;

public sealed class StockFile
{
	[JsonPropertyName("path")]
	public string Path { get; set; } = "";

	[JsonPropertyName("size")]
	public long Size { get; set; }

	[JsonPropertyName("sha256")]
	public string? Sha256 { get; set; }

	[JsonPropertyName("head")]
	public string? Head { get; set; }
}
