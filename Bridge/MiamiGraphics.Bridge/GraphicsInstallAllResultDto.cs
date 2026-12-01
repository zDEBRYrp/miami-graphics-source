namespace MiamiGraphics.Bridge;

public sealed record GraphicsInstallAllResultDto(bool Success, string? ErrorMessage, string[] Steps, ReshadeStatusDto Reshade, Dlss5StatusDto Dlss5, SmoothMotionStatusDto Smooth);
