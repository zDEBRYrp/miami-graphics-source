namespace MiamiGraphics.Core.Services.GunSounds;

public sealed record AwcReplacedWave(uint StreamId, string Codec, int SampleRate, int OldSamples, int NewSamples, double PeakDb, double OldPeakDb);
