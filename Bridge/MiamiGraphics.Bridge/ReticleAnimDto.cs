namespace MiamiGraphics.Bridge;

public sealed record ReticleAnimDto(double FadeMs = 0.0, double AppearMs = 0.0, bool HitPulse = false, double PulseStrength = 35.0, double PulseMs = 250.0, bool HitFlash = false, string? HitColor = "#ff3b3b", string? KillColor = "#ffd22e", double FlashMs = 180.0, string[]? Cycle = null, double CycleMs = 1000.0);
