namespace MiamiGraphics.Bridge;

public sealed record NetDiagPingDto(string Id, string Label, string Host, string? Ip, bool Ok, double AvgMs, double MinMs, double MaxMs, double JitterMs, int LossPct);
