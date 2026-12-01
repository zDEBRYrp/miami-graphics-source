namespace MiamiGraphics.Bridge;

public sealed record MinimapMarkersDto(int Schema = 1, PlayerArrowSettingsDto? Arrow = null, GroupMarkerSettingsDto? Group = null, bool Diagnostic = false);
