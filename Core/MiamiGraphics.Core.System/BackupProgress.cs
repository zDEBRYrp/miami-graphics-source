namespace MiamiGraphics.Core.System;

public sealed record BackupProgress(string Phase, int Percent, string? FileName, long? BytesProcessed, long? BytesTotal, string? ErrorCode, string? ErrorMessage);
