namespace MiamiGraphics.Bridge;

public sealed record MinimapBaseHudDto(MinimapHudShotDto? Small, MinimapHudShotDto? Big, string? Error = null);
