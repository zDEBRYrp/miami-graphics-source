namespace MiamiGraphics.Bridge;

public sealed record BackupProgressDto(string Phase, int Percent, string? FileName, long? BytesProcessed, long? BytesTotal, string? ErrorCode, string? ErrorMessage);
