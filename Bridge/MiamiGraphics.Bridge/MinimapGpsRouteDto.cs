namespace MiamiGraphics.Bridge;

public sealed record MinimapGpsRouteDto(string Id, double StockM, double ShortM, double StockMin, double ShortMin, double ShortAgainstOneWayM, double ShortNoGpsM, double[]? StockLine = null, double[]? ShortLine = null, string? RoadsPng = null, double[]? View = null);
