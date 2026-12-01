using System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class TracerOwnCoreSwitch
{
	public const string EnvName = "MG_CORE_FX";

	public static string? DisabledReason()
	{
		string text = Environment.GetEnvironmentVariable("MG_CORE_FX")?.Trim();
		if (text != null && (text == "0" || text.Equals("false", StringComparison.OrdinalIgnoreCase) || text.Equals("off", StringComparison.OrdinalIgnoreCase)))
		{
			return "fx.switch.env";
		}
		if (!CoreReduxSettings.FxCore)
		{
			return "fx.switch.setting";
		}
		return null;
	}
}
