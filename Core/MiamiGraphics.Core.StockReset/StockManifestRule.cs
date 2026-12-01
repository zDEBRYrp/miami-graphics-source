using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.StockReset;

public sealed class StockManifestRule
{
	[JsonPropertyName("pattern")]
	public string Pattern { get; set; } = "";

	[JsonPropertyName("kind")]
	public string? Kind { get; set; }
}
