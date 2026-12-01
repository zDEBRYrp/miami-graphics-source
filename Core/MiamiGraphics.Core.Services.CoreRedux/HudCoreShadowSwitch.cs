namespace MiamiGraphics.Core.Services.CoreRedux;

public static class HudCoreShadowSwitch
{
	public const string EnvName = "MG_CORE_HUD";

	public static string? DisabledReason()
	{
		if (ShadowEnv.CoreOff)
		{
			return "hud.switch.env_core";
		}
		if (ShadowEnv.Off("MG_CORE_HUD"))
		{
			return "hud.switch.env";
		}
		if (!CoreReduxSettings.HudShadow)
		{
			return "hud.switch.setting";
		}
		return null;
	}
}
