using System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class CoreSealShadowSwitch
{
	public const string EnvName = "MG_CORE_SEAL";

	public static string? DisabledReason()
	{
		if (ShadowEnv.CoreOff)
		{
			return "seal.switch.env_core";
		}
		if (IsOff(Environment.GetEnvironmentVariable("MG_CORE_SEAL")))
		{
			return "seal.switch.env";
		}
		if (!CoreReduxSettings.SealShadow)
		{
			return "seal.switch.setting";
		}
		return null;
	}

	private static bool IsOff(string? v)
	{
		if (v != null)
		{
			if (!(v.Trim() == "0") && !v.Trim().Equals("false", StringComparison.OrdinalIgnoreCase))
			{
				return v.Trim().Equals("off", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}
}
