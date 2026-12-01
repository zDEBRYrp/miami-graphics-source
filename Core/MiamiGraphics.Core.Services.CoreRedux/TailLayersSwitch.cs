using System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class TailLayersSwitch
{
	public const string EnvName = "MG_TAIL_LAYERS";

	public static string? DisabledReason()
	{
		string text = Environment.GetEnvironmentVariable("MG_TAIL_LAYERS")?.Trim();
		if (text == null || (!(text == "0") && !text.Equals("false", StringComparison.OrdinalIgnoreCase) && !text.Equals("off", StringComparison.OrdinalIgnoreCase)))
		{
			return null;
		}
		return "switch.env";
	}
}
