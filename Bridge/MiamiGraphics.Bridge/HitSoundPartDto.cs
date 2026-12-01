namespace MiamiGraphics.Bridge;

public sealed record HitSoundPartDto(string Part, int SampleRate, double MaxSeconds, bool Installed, string? Name);
