using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxHitsKeys
{
	public const string Prefix = "misc.DamageOverlay.";

	private static readonly string[] PerView = new string[15]
	{
		"RampUpDuration", "HoldDuration", "RampDownDuration", "ColorBottom.red", "ColorBottom.green", "ColorBottom.blue", "ColorTop.red", "ColorTop.green", "ColorTop.blue", "GlobalAlphaBottom",
		"GlobalAlphaTop", "SpriteLength", "SpriteBaseWidth", "SpriteTipWidth", "AngleScalingMult"
	};

	public static readonly IReadOnlyList<string> All = PerView.Concat(PerView.Select((string k) => "FP." + k)).Append("ScreenSafeZoneLength").ToArray();

	private static readonly HashSet<string> Known = new HashSet<string>(All, StringComparer.Ordinal);

	public static bool IsKey(string shortName)
	{
		return Known.Contains(shortName);
	}

	public static Dictionary<string, double> Read(string text)
	{
		Dictionary<string, double> dictionary = new Dictionary<string, double>(StringComparer.Ordinal);
		foreach (string item in All)
		{
			double? num = FxVisualSettings.Value(text, "misc.DamageOverlay." + item);
			if (num.HasValue)
			{
				double valueOrDefault = num.GetValueOrDefault();
				dictionary[item] = valueOrDefault;
			}
		}
		return dictionary;
	}
}
