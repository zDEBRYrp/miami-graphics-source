namespace MiamiGraphics.Core.PcDiag;

public sealed record NetPingResult(string Id, string Label, string Host, string? Ip, bool Ok, double AvgMs, double MinMs, double MaxMs, double JitterMs, int LossPct);
