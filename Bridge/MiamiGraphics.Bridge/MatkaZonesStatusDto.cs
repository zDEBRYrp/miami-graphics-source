namespace MiamiGraphics.Bridge;

public sealed record MatkaZonesStatusDto(bool On, bool Foreign, bool Redux, string? Color = null, double? Opacity = null, double? Glow = null);
