using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services;

public sealed class TracerMixDonorResult
{
	public Dictionary<string, string> EffectAliases { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public HashSet<string> Textures { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> Aliases { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public List<string> Warnings { get; } = new List<string>();
}
