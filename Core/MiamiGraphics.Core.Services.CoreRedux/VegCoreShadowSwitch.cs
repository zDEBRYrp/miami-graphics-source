namespace MiamiGraphics.Core.Services.CoreRedux;

public static class VegCoreShadowSwitch
{
	public const string Env = "MG_CORE_VEG";

	public static string? DisabledReason()
	{
		if (ShadowEnv.CoreOff)
		{
			return "veg.switch.env_core";
		}
		if (ShadowEnv.Off("MG_CORE_VEG"))
		{
			return "veg.switch.env";
		}
		if (!CoreReduxSettings.VegShadow)
		{
			return "veg.switch.setting";
		}
		return null;
	}
}
