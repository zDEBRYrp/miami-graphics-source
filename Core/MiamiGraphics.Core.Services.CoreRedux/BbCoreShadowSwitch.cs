namespace MiamiGraphics.Core.Services.CoreRedux;

public static class BbCoreShadowSwitch
{
	public const string Env = "MG_CORE_BB";

	public static string? DisabledReason()
	{
		if (ShadowEnv.CoreOff)
		{
			return "bb.switch.env_core";
		}
		if (ShadowEnv.Off("MG_CORE_BB"))
		{
			return "bb.switch.env";
		}
		if (!CoreReduxSettings.BbShadow)
		{
			return "bb.switch.setting";
		}
		return null;
	}
}
