using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.RestorePoints;

public sealed class RestorePointChunk
{
	[JsonPropertyName("h")]
	public string H { get; set; } = "";

	[JsonPropertyName("l")]
	public int L { get; set; }
}
