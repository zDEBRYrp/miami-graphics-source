namespace MiamiGraphics.Bridge;

public sealed record MinimapRangeStateDto(MinimapCameraDto? Base, MinimapCameraDto? Live, MinimapCameraDto? Vanilla, string BaseSource, string? BaseName, MinimapRangeDto? Applied, bool LiveIsOurs, string? Error = null);
