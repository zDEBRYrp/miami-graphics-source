namespace MiamiGraphics.Bridge;

public sealed record NetDiagSpeedDto(bool Ok, double PingMs, double JitterMs, double DownMbps, double UpMbps, string Server, string? Error);
