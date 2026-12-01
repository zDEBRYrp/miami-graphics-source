using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Gunsmith;

public sealed class GlassState
{
	[JsonPropertyName("textures")]
	public Dictionary<string, GlassTex> Textures { get; set; } = new Dictionary<string, GlassTex>(StringComparer.OrdinalIgnoreCase);

	[JsonIgnore]
	public bool Any
	{
		get
		{
			if (Textures != null)
			{
				return Textures.Count > 0;
			}
			return false;
		}
	}
}
