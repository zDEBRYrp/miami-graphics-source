using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Gunsmith;

public sealed class GlowState
{
	[JsonPropertyName("textures")]
	[JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
	public Dictionary<string, GlowTex> Textures { get; set; } = new Dictionary<string, GlowTex>(StringComparer.OrdinalIgnoreCase);

	[JsonIgnore]
	public bool Any
	{
		get
		{
			if (Textures != null)
			{
				return Textures.Values.Any((GlowTex t) => t != null && t.Mode != GlowMode.Off);
			}
			return false;
		}
	}
}
