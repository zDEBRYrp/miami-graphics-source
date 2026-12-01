using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundExtractOptions
{
	public int SampleRate { get; set; } = 32000;

	public double TrimDb { get; set; } = -60.0;

	public double FadeMs { get; set; } = 5.0;

	public double PeakDb { get; set; } = -1.5;

	public double SilentDb { get; set; } = -50.0;

	public double SameAsVanilla { get; set; } = 0.95;

	public IReadOnlyCollection<string>? WeaponKeys { get; set; }

	public IReadOnlyCollection<string>? VanillaFiles { get; set; }

	public bool ShotOnly { get; set; } = true;
}
