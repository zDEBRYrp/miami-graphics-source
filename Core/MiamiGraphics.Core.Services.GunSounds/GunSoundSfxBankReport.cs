namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class GunSoundSfxBankReport
{
	public string Container { get; set; } = "";

	public int VanillaBytes { get; set; }

	public int Bytes { get; set; }

	public long Limit { get; set; }

	public int RateCap { get; set; }

	public double Trim { get; set; } = 1.0;

	public AwcReplaceReport? Waves { get; set; }
}
