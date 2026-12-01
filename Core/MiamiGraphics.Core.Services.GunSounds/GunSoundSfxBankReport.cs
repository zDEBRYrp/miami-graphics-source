namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundSfxBankReport
{
	public string Container { get; init; } = "";

	public int VanillaBytes { get; init; }

	public int Bytes { get; set; }

	public long Limit { get; init; }

	public int RateCap { get; set; }

	public double Trim { get; set; } = 1.0;

	public AwcReplaceReport? Waves { get; set; }
}
