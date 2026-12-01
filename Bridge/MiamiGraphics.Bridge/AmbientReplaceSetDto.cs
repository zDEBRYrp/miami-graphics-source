namespace MiamiGraphics.Bridge;

public sealed record AmbientReplaceSetDto(bool Ok, string? Error, int DurationMs, bool Trimmed, string? Url);
