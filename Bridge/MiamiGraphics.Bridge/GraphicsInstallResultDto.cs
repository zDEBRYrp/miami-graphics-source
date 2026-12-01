namespace MiamiGraphics.Bridge;

public sealed record GraphicsInstallResultDto(bool Success, string? ErrorMessage, ReshadeStatusDto? Reshade, Dlss5StatusDto? Dlss5);
