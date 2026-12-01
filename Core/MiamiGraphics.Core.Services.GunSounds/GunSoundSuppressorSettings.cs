using System;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record GunSoundSuppressorSettings
{
	public double Strength { get; init; } = 60.0;

	public double Tone { get; init; }

	public double TailMs { get; init; } = 350.0;

	public double CutoffHz
	{
		get
		{
			GunSoundSuppressorSettings gunSoundSuppressorSettings = Clamped();
			double y = gunSoundSuppressorSettings.Strength / 100.0;
			return Math.Clamp(9000.0 * Math.Pow(8.0 / 45.0, y) * Math.Pow(2.0, gunSoundSuppressorSettings.Tone / 100.0), 600.0, 16000.0);
		}
	}

	public double AttenuationDb => -18.0 * Clamped().Strength / 100.0;

	internal string Key => string.Join("|", GunSoundMixLayer.R(Strength), GunSoundMixLayer.R(Tone), GunSoundMixLayer.R(TailMs));

	public GunSoundSuppressorSettings Clamped()
	{
		return this with
		{
			Strength = Math.Clamp(GunSoundMixLayer.Fin(Strength), 0.0, 100.0),
			Tone = Math.Clamp(GunSoundMixLayer.Fin(Tone), -100.0, 100.0),
			TailMs = Math.Clamp(double.IsFinite(TailMs) ? TailMs : 350.0, 60.0, 1500.0)
		};
	}
}
