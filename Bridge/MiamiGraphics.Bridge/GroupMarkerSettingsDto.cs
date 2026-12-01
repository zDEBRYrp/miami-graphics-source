namespace MiamiGraphics.Bridge;

public sealed record GroupMarkerSettingsDto(string Source = "native", string? PresetId = null, string? PngPath = null, MarkerFxDto? Fx = null, string Heading = "native", double HeadingSize = 1.0, bool SameForHigherLower = true, string? IconId = null);
