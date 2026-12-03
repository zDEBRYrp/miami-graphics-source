namespace MiamiGraphics.Bridge;

public sealed record GtaPathInfoDto(string ResolvedPath, string? OverridePath, string AutoDetectedPath, bool OverrideActive, bool Valid, string? MajesticPath = null, bool MajesticElsewhere = false, bool MajesticInstallable = true);
