namespace MiamiGraphics.Core.Services.CoreRedux;

public static class WeaponsCoreShadowSwitch
{
	public const string EnvName = "MG_CORE_WEAPONS";

	public static string? DisabledReason()
	{
		if (ShadowEnv.CoreOff)
		{
			return "weapons.switch.env_core";
		}
		if (ShadowEnv.Off("MG_CORE_WEAPONS"))
		{
			return "weapons.switch.env";
		}
		if (!CoreReduxSettings.WeaponsShadow)
		{
			return "weapons.switch.setting";
		}
		return null;
	}
}
