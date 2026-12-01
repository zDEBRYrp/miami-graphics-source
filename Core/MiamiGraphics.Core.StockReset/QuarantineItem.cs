using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.StockReset;

public sealed class QuarantineItem
{
	[JsonPropertyName("path")]
	public string Path { get; set; } = "";

	[JsonPropertyName("type")]
	public string Type { get; set; } = "file";

	[JsonPropertyName("kind")]
	public string Kind { get; set; } = "other";

	[JsonPropertyName("files")]
	public int Files { get; set; } = 1;

	[JsonPropertyName("bytes")]
	public long Bytes { get; set; }

	[JsonPropertyName("state")]
	public string State { get; set; } = "pending";

	[JsonPropertyName("error")]
	public string? Error { get; set; }
}
