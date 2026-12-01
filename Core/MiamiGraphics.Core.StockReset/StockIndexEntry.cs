using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.StockReset;

public sealed class StockIndexEntry
{
	[JsonPropertyName("id")]
	public string Id { get; set; } = "";

	[JsonPropertyName("edition")]
	public string Edition { get; set; } = "";

	[JsonPropertyName("store")]
	public string Store { get; set; } = "";

	[JsonPropertyName("exeVersion")]
	public string? ExeVersion { get; set; }

	[JsonPropertyName("exeSha256")]
	public string ExeSha256 { get; set; } = "";

	[JsonPropertyName("file")]
	public string File { get; set; } = "";

	[JsonPropertyName("sha256")]
	public string? Sha256 { get; set; }
}
