namespace MiamiGraphics.Bridge;

public sealed record ArmorTypeStateDto(string Type, bool Installed, string? WorkId, string? WorkName, string? GlbUrl, bool Stale);
