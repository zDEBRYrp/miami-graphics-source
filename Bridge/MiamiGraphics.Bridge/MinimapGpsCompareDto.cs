namespace MiamiGraphics.Bridge;

public sealed record MinimapGpsCompareDto(bool Found, int ChangedNodes, int ChangedLinks, MinimapGpsRouteDto[] Routes, double[]? Bounds = null);
