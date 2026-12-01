namespace MiamiGraphics.Core.Services.CoreRedux;

public static class MinimapShotShadowSwitch
{
	public const string Env = "MG_CORE_HUD_PREVIEW";

	public static string? DisabledReason()
	{
		string text = HudCoreShadowSwitch.DisabledReason();
		if (text == null)
		{
			if (!ShadowEnv.Off("MG_CORE_HUD_PREVIEW"))
			{
				return null;
			}
			text = "hud.switch.env_preview";
		}
		return text;
	}
}
