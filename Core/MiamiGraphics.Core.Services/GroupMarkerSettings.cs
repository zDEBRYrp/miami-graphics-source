namespace MiamiGraphics.Core.Services;

public sealed record GroupMarkerSettings(string Source = "native", string? PresetId = null, string? PngPath = null, MarkerFx? Fx = null, string Heading = "native", double HeadingSize = 1.0, bool SameForHigherLower = true);
