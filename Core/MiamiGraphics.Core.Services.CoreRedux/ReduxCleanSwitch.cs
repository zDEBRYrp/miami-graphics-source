using System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class ReduxCleanSwitch
{
	public const string EnvName = "MG_REDUX_CLEAN";

	public static string? DisabledReason()
	{
		string text = Environment.GetEnvironmentVariable("MG_REDUX_CLEAN")?.Trim();
		if (text != null && (text == "0" || text.Equals("false", StringComparison.OrdinalIgnoreCase) || text.Equals("off", StringComparison.OrdinalIgnoreCase)))
		{
			return "clean.switch.env";
		}
		if (!CoreReduxSettings.CleanSets)
		{
			return "clean.switch.setting";
		}
		return null;
	}
}
