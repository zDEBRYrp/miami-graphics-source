namespace MiamiGraphics.Bridge;

public sealed record JreEnsureResultDto(bool Success, bool AlreadyInstalled, string JrePath, long DownloadedBytes, string? ErrorMessage);
