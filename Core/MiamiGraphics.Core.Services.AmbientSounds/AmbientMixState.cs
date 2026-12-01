using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed class AmbientMixState
{
	public int V { get; set; } = 1;

	public Dictionary<string, int> Levels { get; set; } = new Dictionary<string, int>(StringComparer.Ordinal);

	public Dictionary<string, AmbientMixTouched> Sounds { get; set; } = new Dictionary<string, AmbientMixTouched>(StringComparer.OrdinalIgnoreCase);

	public string? FileSha { get; set; }

	public DateTime? AppliedAt { get; set; }
}
