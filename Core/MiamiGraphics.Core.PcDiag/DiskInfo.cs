namespace MiamiGraphics.Core.PcDiag;

public sealed record DiskInfo(string Model, DiskMedia Media, DiskBus Bus, long SizeBytes);
