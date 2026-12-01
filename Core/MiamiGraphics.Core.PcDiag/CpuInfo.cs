namespace MiamiGraphics.Core.PcDiag;

public sealed record CpuInfo(string Name, int Cores, int Threads, int MaxClockMhz, int L3CacheKb);
