namespace MiamiGraphics.Core.System.Disk;

public sealed record DiskGovernorStatus(bool Enabled, bool FastMode, bool SensorOk, string? SensorProblem, string? Disk, double Scale, double? BusyPercent, bool Foreign, int ActiveWriters);
