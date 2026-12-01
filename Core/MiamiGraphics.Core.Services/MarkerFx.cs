namespace MiamiGraphics.Core.Services;

public sealed record MarkerFx(double Size = 1.0, double Opacity = 1.0, string? Tint = null, string TintMode = "multiply", string? OutlineColor = null, double OutlineWidth = 0.0, string? GlowColor = null, double GlowStrength = 0.0);
