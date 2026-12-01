namespace MiamiGraphics.Bridge;

public sealed record InjectResultDto(bool Success, string? ErrorMessage, string? WorkDir, bool Warning = false);
