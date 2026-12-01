using System;

namespace MiamiGraphics.Core.Services.CoreRedux;

internal static class ShadowEnv
{
	public static bool CoreOff
	{
		get
		{
			if (!IsOff(Environment.GetEnvironmentVariable("MG_CORE")))
			{
				return !CoreReduxSettings.Core;
			}
			return true;
		}
	}

	public static bool IsOff(string? v)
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

	public static bool Off(string envName)
	{
		return IsOff(Environment.GetEnvironmentVariable(envName));
	}
}
