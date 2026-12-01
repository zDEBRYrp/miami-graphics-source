namespace MiamiGraphics.Bridge;

public sealed record MinimapMarkersToolDto(MinimapMarkersDto? Markers = null, MinimapBlipIconsDto? Blips = null, string? WorkId = null, string? WorkName = null, string? WorldMarkPngPath = null, string? WorldMarkIconId = null);
