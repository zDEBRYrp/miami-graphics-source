namespace MiamiGraphics.Core.PcDiag;

public sealed record RamStickInfo(string BankLabel, string DeviceLocator, string SlotName, long CapacityBytes, int RatedMt, int ConfiguredMt, int SmbiosMemoryType, string Manufacturer, string PartNumber = "");
