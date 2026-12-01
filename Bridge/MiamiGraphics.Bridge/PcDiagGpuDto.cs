namespace MiamiGraphics.Bridge;

public sealed record PcDiagGpuDto(string Name, int VramGb, string DriverVersion, string DriverDate, bool IsIntegrated);
