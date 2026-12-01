using System;

namespace MiamiGraphics.Core.Services;

public static class ReticleReloadKind
{
	public const string Ring = "ring";

	public const string Line = "line";

	public const string Icon = "icon";

	public static string Normalize(string? v)
	{
		if (!string.Equals(v, "line", StringComparison.OrdinalIgnoreCase))
		{
			if (!string.Equals(v, "icon", StringComparison.OrdinalIgnoreCase))
			{
				return "ring";
			}
			return "icon";
		}
		return "line";
	}
}
