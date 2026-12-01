using System;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxHitState
{
	public const string Alive = "alive";

	public const string Dead = "dead";

	public static string Of(string table)
	{
		if (!table.Contains("_DEAD", StringComparison.OrdinalIgnoreCase))
		{
			return "alive";
		}
		return "dead";
	}
}
