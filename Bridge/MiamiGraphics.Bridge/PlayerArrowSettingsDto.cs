namespace MiamiGraphics.Bridge;

public sealed record PlayerArrowSettingsDto(string Source = "native", string? PresetId = null, string? PngPath = null, MarkerFxDto? Fx = null);
