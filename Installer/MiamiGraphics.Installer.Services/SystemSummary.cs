namespace MiamiGraphics.Installer.Services;

public sealed record SystemSummary(bool HasOldInstall, string? OldInstallPath, string HumanText);
