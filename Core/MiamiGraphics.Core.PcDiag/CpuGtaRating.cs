namespace MiamiGraphics.Core.PcDiag;

public sealed record CpuGtaRating(CpuTier Tier, string FamilyLabel, bool IsHybrid, bool IsX3D, bool IsLaptop, bool Parsed);
