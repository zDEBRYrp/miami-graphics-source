namespace MiamiGraphics.Bridge;

public sealed record MinimapScreenDto(int Width, int Height, int AspectRatio, bool Windowed, bool FromSettingsXml, string SettingsPath);
