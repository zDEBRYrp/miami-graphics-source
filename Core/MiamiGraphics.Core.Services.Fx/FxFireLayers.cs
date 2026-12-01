using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxFireLayers
{
	public const string Fire = "fire";

	public const string Smoke = "smoke";

	public const string Sparks = "sparks";

	public const string Debris = "debris";

	public const string Glow = "glow";

	public static readonly IReadOnlyList<string> All = new string[5] { "fire", "smoke", "sparks", "debris", "glow" };

	public static bool IsLayer(string? s)
	{
		if (s != null)
		{
			return All.Contains(s, StringComparer.Ordinal);
		}
		return false;
	}
}
