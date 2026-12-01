using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class ArenaClone
{
	[JsonPropertyName("src")]
	public string Src { get; set; } = "";

	[JsonPropertyName("name")]
	public string Name { get; set; } = "";

	[JsonPropertyName("mlo")]
	public string Mlo { get; set; } = "";

	[JsonPropertyName("tex")]
	public string? Tex { get; set; }

	[JsonPropertyName("texs")]
	public List<string>? Texs { get; set; }

	[JsonPropertyName("key")]
	public string? Key { get; set; }

	public IReadOnlyList<string> AllTex()
	{
		List<string> texs = Texs;
		if (texs == null || texs.Count <= 0)
		{
			return string.IsNullOrWhiteSpace(Tex) ? Array.Empty<string>() : new string[1] { Tex };
		}
		return Texs.Where((string t) => !string.IsNullOrWhiteSpace(t)).ToList();
	}
}
