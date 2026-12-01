namespace MiamiGraphics.Core.Services.CoreRedux;

public static class OptCoreShadowSwitch
{
	public const string Env = "MG_CORE_OPT";

	public static string? DisabledReason()
	{
		if (ShadowEnv.CoreOff)
		{
			return "opt.switch.env_core";
		}
		if (ShadowEnv.Off("MG_CORE_OPT"))
		{
			return "opt.switch.env";
		}
		if (!CoreReduxSettings.OptShadow)
		{
			return "opt.switch.setting";
		}
		return null;
	}
}
