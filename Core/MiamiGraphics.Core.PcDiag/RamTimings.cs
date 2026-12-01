namespace MiamiGraphics.Core.PcDiag;

public sealed record RamTimings(int Cl, int Trcd, bool RcdExact, RamTimingSource Source, int ProfileMt, int ProfileCl);
