using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Gunsmith;

public sealed class GunBrief
{
	[JsonPropertyName("name")]
	public string Name { get; set; }

	[JsonPropertyName("edited")]
	public bool Edited { get; set; }
}
