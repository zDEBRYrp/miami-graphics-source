namespace MiamiGraphics.Core.Services.CoreRedux;

public static class PlaceBuildShadowSwitch
{
	public const string Env = "MG_CORE_SHADOW_PLACE_BUILD";

	public static string? DisabledReason()
	{
		if (ShadowEnv.CoreOff)
		{
			return "place.switch.env_core";
		}
		if (ShadowEnv.Off("MG_CORE_SHADOW_PLACE_BUILD"))
		{
			return "place.switch.env";
		}
		if (!CoreReduxSettings.PlaceBuildShadow)
		{
			return "place.switch.setting";
		}
		return null;
	}
}
