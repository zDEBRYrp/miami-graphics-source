namespace MiamiGraphics.Bridge;

public sealed record AppUpdateInstallResultDto(bool Success, string? ErrorMessage, string? InstallerPath);
