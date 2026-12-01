namespace MiamiGraphics.Core.Services.Hud;

public sealed record HudTargetHpStatus(HudTargetHpPart? Installed, bool InGame, bool Foreign, string? Path);
