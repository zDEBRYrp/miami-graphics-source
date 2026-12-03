using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Parser;

public sealed class CoverRiskInfo
{
	[JsonPropertyName("v")]
	public int V { get; set; } = 2;

	[JsonPropertyName("objects")]
	public List<CoverRiskObject> Objects { get; set; } = new List<CoverRiskObject>();
}
