namespace MiamiGraphics.Bridge;

public sealed record MinimapLayoutDto(string Ratio, string Placement, bool Transparent = false, double? PosX = null, double? PosY = null, double ScaleX = 1.0, double ScaleY = 1.0);
