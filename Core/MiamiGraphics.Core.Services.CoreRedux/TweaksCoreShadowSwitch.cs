namespace MiamiGraphics.Core.Services.CoreRedux;

public static class TweaksCoreShadowSwitch
{
	public const string TweaksEnv = "MG_CORE_TWEAKS";

	public const string SkyEnv = "MG_CORE_SKY";

	public static string? TweaksDisabledReason()
	{
		if (ShadowEnv.CoreOff)
		{
			return "tweaks.switch.env_core";
		}
		if (ShadowEnv.Off("MG_CORE_TWEAKS"))
		{
			return "tweaks.switch.env";
		}
		if (!CoreReduxSettings.TweaksShadow)
		{
			return "tweaks.switch.setting";
		}
		return null;
	}

	public static string? SkyDisabledReason()
	{
		if (ShadowEnv.CoreOff)
		{
			return "sky.switch.env_core";
		}
		if (ShadowEnv.Off("MG_CORE_SKY"))
		{
			return "sky.switch.env";
		}
		if (!CoreReduxSettings.SkyShadow)
		{
			return "sky.switch.setting";
		}
		return null;
	}
}
