using System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class FxStructShadowSwitch
{
	public const string Env = "MG_CORE_FX_STRUCT";

	public static bool IsOn(string? v)
	{
		if (v != null)
		{
			if (!(v.Trim() == "1") && !v.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
			{
				return v.Trim().Equals("on", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}

	public static string? DisabledReason()
	{
		if (ShadowEnv.CoreOff)
		{
			return "fx.switch.env_core";
		}
		if (ShadowEnv.Off("MG_CORE_FX"))
		{
			return "fx.switch.env_fx";
		}
		if (!IsOn(Environment.GetEnvironmentVariable("MG_CORE_FX_STRUCT")))
		{
			return "fx.switch.struct_off";
		}
		return null;
	}
}
