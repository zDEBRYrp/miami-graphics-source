namespace MiamiGraphics.Bridge;

public sealed record MinimapBaseHudDto(MinimapHudShotDto? Small, MinimapHudShotDto? Big, string? Error = null)
{
    public MinimapHudShotDto? Small { get; set; } = Small;
    public MinimapHudShotDto? Big { get; set; } = Big;
}
