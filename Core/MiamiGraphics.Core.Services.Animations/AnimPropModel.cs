using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Animations;

public sealed class AnimPropModel
{
	[JsonPropertyName("src")]
	public string Src { get; set; } = "";

	[JsonPropertyName("f")]
	public string File { get; set; } = "";

	[JsonPropertyName("txd")]
	public List<string>? Txd { get; set; }

	[JsonIgnore]
	public bool IsMajestic => Src == "mj";
}
