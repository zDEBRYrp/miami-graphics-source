namespace MiamiGraphics.Bridge;

public sealed record MinimapMarkersToolStatusDto(MinimapMarkersToolDto? Installed, bool InGame, bool OwnMarkers, bool Checked = true);
