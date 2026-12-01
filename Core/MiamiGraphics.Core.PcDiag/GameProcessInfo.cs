namespace MiamiGraphics.Core.PcDiag;

public sealed record GameProcessInfo(string ProcessName, string PriorityClass, int AffinityCores, int TotalCores);
