namespace MiamiGraphics.Bridge;

public sealed record AmbientWaveDto(string Key, int DurationMs, int SampleRate, bool Replaceable, string? Why, AmbientMineDto? Mine);
