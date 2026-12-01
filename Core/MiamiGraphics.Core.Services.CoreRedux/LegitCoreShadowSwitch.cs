namespace MiamiGraphics.Core.Services.CoreRedux;

public static class LegitCoreShadowSwitch
{
	public const string EnvName = "MG_CORE_LEGIT";

	public static string? DisabledReason()
	{
		if (ShadowEnv.CoreOff)
		{
			return "legit.switch.env_core";
		}
		if (ShadowEnv.Off("MG_CORE_LEGIT"))
		{
			return "legit.switch.env";
		}
		if (!CoreReduxSettings.LegitShadow)
		{
			return "legit.switch.setting";
		}
		return null;
	}
}
