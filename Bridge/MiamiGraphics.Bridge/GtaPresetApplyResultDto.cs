namespace MiamiGraphics.Bridge;

public sealed record GtaPresetApplyResultDto(bool Success, string? ErrorMessage, string TargetPath, string? BackupPath, bool GameWasRunning);
