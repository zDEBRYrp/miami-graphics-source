using System;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record GunSoundMixBus
{
	public double Glue { get; init; }

	public double CeilingDb { get; init; } = -0.3;

	public double OutputDb { get; init; }

	public bool IsNeutral
	{
		get
		{
			if (Glue <= 0.0 && OutputDb == 0.0)
			{
				return Math.Abs(CeilingDb - -0.3) < 1E-09;
			}
			return false;
		}
	}

	internal string Key => string.Join("|", GunSoundMixLayer.R(Glue), GunSoundMixLayer.R(CeilingDb), GunSoundMixLayer.R(OutputDb));

	public GunSoundMixBus Clamped()
	{
		return this with
		{
			Glue = Math.Clamp(GunSoundMixLayer.Fin(Glue), 0.0, 100.0),
			CeilingDb = (double.IsFinite(CeilingDb) ? Math.Clamp(CeilingDb, -12.0, -0.1) : (-0.3)),
			OutputDb = Math.Clamp(GunSoundMixLayer.Fin(OutputDb), -24.0, 12.0)
		};
	}
}
