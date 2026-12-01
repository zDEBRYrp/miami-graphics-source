namespace MiamiGraphics.Core.System;

public sealed record GameBackupMoveProgress(string Phase, int Percent, string? FileName, long BytesDone, long BytesTotal, string? Error);
