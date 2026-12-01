namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record WavInfo(int FormatTag, int Channels, int SampleRate, int BitsPerSample, long DataBytes, int DurationMs)
{
	public bool IsPcm16Mono
	{
		get
		{
			if (FormatTag == 1 && Channels == 1)
			{
				return BitsPerSample == 16;
			}
			return false;
		}
	}
}
