namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record HitSoundPartBudget(string Part, uint Wave, int SampleRate, int MaxSamples)
{
	public double MaxSeconds
	{
		get
		{
			if (SampleRate <= 0)
			{
				return 0.0;
			}
			return (double)MaxSamples / (double)SampleRate;
		}
	}
}
