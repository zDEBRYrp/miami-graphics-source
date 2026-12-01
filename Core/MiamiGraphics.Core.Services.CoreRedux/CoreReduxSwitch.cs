using System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class CoreReduxSwitch
{
	public const string EnvName = "MG_CORE_REDUX";

	private static readonly object Gate = new object();

	private static string? _tripped;

	public static string? TrippedBy
	{
		get
		{
			lock (Gate)
			{
				return _tripped;
			}
		}
	}

	public static string? DisabledReason()
	{
		if (IsOff(Environment.GetEnvironmentVariable("MG_CORE_REDUX")))
		{
			return "switch.env";
		}
		if (Environment.GetEnvironmentVariable("MG_CORE") == "0")
		{
			return "switch.env_core";
		}
		if (!CoreReduxSettings.Core)
		{
			return "switch.setting_core";
		}
		if (!CoreReduxSettings.Enabled)
		{
			return "switch.setting";
		}
		lock (Gate)
		{
			return (_tripped == null) ? null : "switch.tripped";
		}
	}

	public static void Trip(string reasonKey)
	{
		lock (Gate)
		{
			if (_tripped == null)
			{
				_tripped = reasonKey;
			}
		}
	}

	internal static void ResetForTests()
	{
		lock (Gate)
		{
			_tripped = null;
		}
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
