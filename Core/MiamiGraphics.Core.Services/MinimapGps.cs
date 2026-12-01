namespace MiamiGraphics.Core.Services;

public sealed record MinimapGps(string? MarkerColor = null, string MarkerIcon = "stock", string? MarkerPngPath = null, string LineColorMode = "marker", string? LineColor = null, double LineWidth = 1.0, string? DistanceBig = null, string? DistanceSmall = null, string RouteMode = "stock", bool RouteKeepClosed = true);
