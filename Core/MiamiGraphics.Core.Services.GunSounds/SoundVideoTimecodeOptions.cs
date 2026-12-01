namespace MiamiGraphics.Core.Services.GunSounds;

public sealed class SoundVideoTimecodeOptions
{
	public int WorkRate { get; set; } = 16000;

	public double RiseDb { get; set; } = 7.0;

	public double AboveBackgroundDb { get; set; } = 12.0;

	public double BelowLoudestDb { get; set; } = 15.0;

	public double MinIntervalMs { get; set; } = 45.0;

	public double BurstGapSec { get; set; } = 1.0;

	public double SwitchGapSec { get; set; } = 2.0;

	public double SameGunSimilarity { get; set; } = 0.9;

	public double OtherGunSimilarity { get; set; } = 0.7;

	public double MaxBurstSec { get; set; } = 12.0;

	public double LeadSec { get; set; } = 1.0;

	public double SingleShotMaxBelowLoudestDb { get; set; } = 8.0;

	public double MinMatchScore { get; set; } = 0.6;

	public int MaxSegments { get; set; } = 80;
}
