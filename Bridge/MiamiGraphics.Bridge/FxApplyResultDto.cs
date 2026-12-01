namespace MiamiGraphics.Bridge;

public sealed record FxApplyResultDto(bool Success, string? ErrorMessage, string? WorkDir, FxVerifyDto? Verify, int Cores, int Metas, int Weapons);
