namespace MiamiGraphics.Bridge;

public sealed record PcDiagRamStickDto(string Slot, int CapacityGb, int RatedMt, int ConfiguredMt, string MemType, string PartNumber = "", int Cl = 0, int Trcd = 0, bool RcdExact = false, string TimingSource = "Unknown", int ProfileMt = 0, int ProfileCl = 0);
