namespace MiamiGraphics.Bridge;

public sealed record RendererEnsureResultDto(bool Success, bool AlreadyInstalled, string RendererPath, long DownloadedBytes, string? ErrorMessage);
