namespace MiamiGraphics.Bridge;

public sealed record MyMarkerPresetDto(string Id, string Name, string SavedAt, MinimapMarkersDto Markers, string? BasePresetId = null);
