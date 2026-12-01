using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Gunsmith;

public sealed class PackInfo
{
	[JsonPropertyName("name")]
	public string Name { get; set; }

	[JsonPropertyName("guns")]
	public List<GunBrief> Guns { get; set; } = new List<GunBrief>();
}
