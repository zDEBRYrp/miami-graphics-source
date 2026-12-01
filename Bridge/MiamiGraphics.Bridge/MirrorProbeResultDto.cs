namespace MiamiGraphics.Bridge;

public sealed record MirrorProbeResultDto(bool Success, string Mirror, double? SpeedMbPerSecond, string? ErrorMessage);
