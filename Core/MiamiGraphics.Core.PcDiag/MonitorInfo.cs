namespace MiamiGraphics.Core.PcDiag;

public sealed record MonitorInfo(string Name, string DeviceName, string Adapter, int Width, int Height, int CurrentHz, int MaxHz, bool IsPrimary);
