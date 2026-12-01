using System;

namespace MiamiGraphics.Shell.Admin;

public static class GunpackKinds
{
	public const string Standard = "standard";

	public const string Animated = "animated";

	public static bool IsAnimated(string? kind)
	{
		return string.Equals(kind, "animated", StringComparison.OrdinalIgnoreCase);
	}
}
