using System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class SoundWearShadowSwitch
{
	public const string SoundEnv = "MG_CORE_GUNSOUND";

	public const string WearEnv = "MG_CORE_WEAR";

	public static bool IsWear(string op)
	{
		return op.StartsWith("wear.", StringComparison.Ordinal);
	}

	public static string? DisabledReason(string op)
	{
		string text = (IsWear(op) ? "wear" : "sound");
		if (ShadowEnv.CoreOff)
		{
			return text + ".switch.env_core";
		}
		if (IsWear(op))
		{
			if (ShadowEnv.Off("MG_CORE_WEAR"))
			{
				return "wear.switch.env";
			}
			if (!CoreReduxSettings.WearShadow)
			{
				return "wear.switch.setting";
			}
			return null;
		}
		if (ShadowEnv.Off("MG_CORE_WEAPONS") || ShadowEnv.Off("MG_CORE_GUNSOUND"))
		{
			return "sound.switch.env";
		}
		if (!CoreReduxSettings.SoundShadow)
		{
			return "sound.switch.setting";
		}
		return null;
	}
}
