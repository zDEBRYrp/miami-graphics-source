namespace MiamiGraphics.Core.System.Disk;

public readonly record struct DiskSample(double BusyPercent, double QueueLength, double LatencyMs);
