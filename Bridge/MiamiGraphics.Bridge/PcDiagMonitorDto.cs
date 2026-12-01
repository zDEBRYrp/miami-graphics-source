namespace MiamiGraphics.Bridge;

public sealed record PcDiagMonitorDto(string Name, string DeviceName, string Adapter, int Width, int Height, int CurrentHz, int MaxHz, bool IsPrimary);
