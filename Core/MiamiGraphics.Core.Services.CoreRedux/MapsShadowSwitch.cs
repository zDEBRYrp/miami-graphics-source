namespace MiamiGraphics.Core.Services.CoreRedux;

public static class MapsShadowSwitch
{
	public const string Env = "MG_CORE_MAPS";

	public static string? DisabledReason()
	{
		if (ShadowEnv.CoreOff)
		{
			return "maps.switch.env_core";
		}
		if (ShadowEnv.Off("MG_CORE_MAPS"))
		{
			return "maps.switch.env";
		}
		if (!CoreReduxSettings.MapsShadow)
		{
			return "maps.switch.setting";
		}
		return null;
	}
}
