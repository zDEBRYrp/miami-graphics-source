namespace MiamiGraphics.Bridge;

public sealed record ReshadeStatusDto(bool Installed, string? Mode, string? Preset, string? ProxyPath, ReshadeHotkeyDto? OverlayKey = null, bool InMajestic = false, bool InGameFolder = false, string? GameFolder = null, bool Ours = false);
