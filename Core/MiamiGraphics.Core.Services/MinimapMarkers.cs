namespace MiamiGraphics.Core.Services;

public sealed record MinimapMarkers(int Schema = 1, PlayerArrowSettings? Arrow = null, GroupMarkerSettings? Group = null, bool Diagnostic = false);
