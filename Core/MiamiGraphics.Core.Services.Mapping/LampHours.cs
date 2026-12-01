using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Mapping;

public sealed class LampHours
{
	[JsonPropertyName("from")]
	public int From { get; set; } = 20;

	[JsonPropertyName("to")]
	public int To { get; set; } = 6;
}
