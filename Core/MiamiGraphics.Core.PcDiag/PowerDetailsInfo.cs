namespace MiamiGraphics.Core.PcDiag;

public sealed record PowerDetailsInfo(int? MinProcessorPercent, bool? UsbSelectiveSuspend, int? PcieAspm);
