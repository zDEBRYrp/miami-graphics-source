namespace MiamiGraphics.Bridge;

public sealed record ReticleReloadDto(bool Enabled = false, string? Kind = "ring", int Segments = 0, double Size = 22.0, double Thickness = 2.5, string? Color = "#ffffff", int TrackOpacity = 35, double OffsetY = 26.0, double OffsetX = 0.0, bool EndFlash = false);
