namespace MiamiGraphics.Core.Services.AmbientSounds;

public sealed record AmbientWave(string Key, string Container, uint StreamId, int SampleRate, int DurationMs, bool Replaceable, string? Why);
