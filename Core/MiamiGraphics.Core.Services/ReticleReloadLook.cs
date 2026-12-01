using System;

namespace MiamiGraphics.Core.Services;

public static class ReticleReloadLook
{
	public const string Keep = "keep";

	public const string Dim = "dim";

	public const string Game = "game";

	public static string Normalize(string? v)
	{
		if (!string.Equals(v, "dim", StringComparison.OrdinalIgnoreCase))
		{
			if (!string.Equals(v, "game", StringComparison.OrdinalIgnoreCase))
			{
				return "keep";
			}
			return "game";
		}
		return "dim";
	}
}
