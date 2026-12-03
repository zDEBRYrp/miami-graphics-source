using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Parser;

public sealed class CoverRiskObject
{
	[JsonPropertyName("name")]
	public string Name { get; set; } = "";

	[JsonPropertyName("kind")]
	public string Kind { get; set; } = "";

	[JsonPropertyName("how")]
	public List<string> How { get; set; } = new List<string>();

	[JsonPropertyName("where")]
	public string Where { get; set; } = "";
}
