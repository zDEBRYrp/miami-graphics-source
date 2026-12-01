namespace MiamiGraphics.Bridge;

public sealed record SmoothMotionStatusDto(bool Supported, bool Enabled, bool Detectable, bool HagsEnabled, double DriverVersion, string MinDriver, string? Detail);
