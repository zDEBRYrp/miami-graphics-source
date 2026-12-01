namespace MiamiGraphics.Bridge;

public sealed record GtaDisplaySettingsDto(int ScreenWidth, int ScreenHeight, int RefreshRate, int AspectRatio, int Windowed, bool VSync);
