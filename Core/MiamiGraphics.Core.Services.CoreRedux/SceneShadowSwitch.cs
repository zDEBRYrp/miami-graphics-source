using System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class SceneShadowSwitch
{
	public const string Env = "MG_CORE_SHADOW_SCENES";

	public static string? DisabledReason()
	{
		if (ShadowEnv.CoreOff)
		{
			return "scene.switch.env_core";
		}
		string text = Environment.GetEnvironmentVariable("MG_CORE_SHADOW_SCENES")?.Trim();
		if (!(text == "1") && !string.Equals(text, "true", StringComparison.OrdinalIgnoreCase) && !string.Equals(text, "on", StringComparison.OrdinalIgnoreCase))
		{
			return "scene.switch.off";
		}
		return null;
	}
}
