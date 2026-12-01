namespace MiamiGraphics.Core.Services.CoreRedux;

public static class TexCoreShadowSwitch
{
	public const string Env = "MG_CORE_TEX";

	public static string? DisabledReason()
	{
		if (ShadowEnv.CoreOff)
		{
			return "tex.switch.env_core";
		}
		if (ShadowEnv.Off("MG_CORE_TEX"))
		{
			return "tex.switch.env";
		}
		if (!CoreReduxSettings.TexShadow)
		{
			return "tex.switch.setting";
		}
		return null;
	}
}
