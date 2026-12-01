namespace MiamiGraphics.Bridge;

public sealed record PauseMapZoomStateDto(double BaseEntry, double BaseFarthest, double StockEntry, double StockFarthest, bool Vector, string BaseSource, string? BaseName, double? Applied, bool LiveIsOurs, string? Error = null);
