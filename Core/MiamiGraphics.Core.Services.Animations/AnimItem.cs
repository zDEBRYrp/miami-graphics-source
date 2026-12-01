using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Animations;

public sealed class AnimItem
{
	[JsonPropertyName("k")]
	public string Key { get; set; } = "";

	[JsonPropertyName("d")]
	public string Dict { get; set; } = "";

	[JsonPropertyName("c")]
	public string Clip { get; set; } = "";

	[JsonPropertyName("cat")]
	public string Category { get; set; } = "";

	[JsonPropertyName("n")]
	public Dictionary<string, string> Names { get; set; } = new Dictionary<string, string>();

	[JsonPropertyName("src")]
	public string Src { get; set; } = "";

	[JsonPropertyName("in")]
	public string? Intro { get; set; }

	[JsonPropertyName("out")]
	public string? Outro { get; set; }

	[JsonPropertyName("game")]
	public int Game { get; set; }

	[JsonPropertyName("pl")]
	public List<AnimProp>? Props { get; set; }

	[JsonIgnore]
	public bool IsMajestic => Src == "mj";

	[JsonIgnore]
	public string File => Dict.ToLowerInvariant() + ".ycd";

	[JsonIgnore]
	public string Title
	{
		get
		{
			if (!Names.TryGetValue("ru", out string value))
			{
				return Clip;
			}
			return value;
		}
	}
}
