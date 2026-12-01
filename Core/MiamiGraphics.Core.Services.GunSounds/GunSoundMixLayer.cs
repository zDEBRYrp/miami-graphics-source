using System;
using System.Globalization;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record GunSoundMixLayer
{
	public string Role { get; init; } = "extra";

	public double GainDb { get; init; }

	public double DelayMs { get; init; }

	public double PitchSt { get; init; }

	public double LowCutHz { get; init; }

	public double HighCutHz { get; init; }

	public double LengthMs { get; init; }

	public bool Mute { get; init; }

	public bool Solo { get; init; }

	internal string Key => string.Join("|", Role, R(GainDb), R(DelayMs), R(PitchSt), R(LowCutHz), R(HighCutHz), R(LengthMs), Mute ? "m" : "", Solo ? "s" : "");

	public GunSoundMixLayer Clamped()
	{
		return this with
		{
			Role = GunSoundMixRoles.Normalize(Role),
			GainDb = Math.Clamp(Fin(GainDb), -36.0, 12.0),
			DelayMs = Math.Clamp(Fin(DelayMs), 0.0, 400.0),
			PitchSt = Math.Clamp(Fin(PitchSt), -12.0, 12.0),
			LowCutHz = ((Fin(LowCutHz) < 20.0) ? 0.0 : Math.Min(LowCutHz, 2000.0)),
			HighCutHz = ((Fin(HighCutHz) < 500.0) ? 0.0 : Math.Min(HighCutHz, 20000.0)),
			LengthMs = ((Fin(LengthMs) < 20.0) ? 0.0 : Math.Min(LengthMs, 8000.0))
		};
	}

	internal static double Fin(double v)
	{
		if (!double.IsFinite(v))
		{
			return 0.0;
		}
		return v;
	}

	internal static string R(double v)
	{
		return Math.Round(v, 2).ToString(CultureInfo.InvariantCulture);
	}
}
