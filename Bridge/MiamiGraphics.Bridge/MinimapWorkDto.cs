namespace MiamiGraphics.Bridge;

public sealed record MinimapWorkDto(string Id, string Name, string SavedAt, MinimapTweaksDto Tweaks, string? Code = null, bool FromCode = false, string? BaseKind = null, string? BaseId = null, string? BaseName = null);
