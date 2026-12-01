namespace MiamiGraphics.Core.System;

public sealed record DataMoveProgress(string Phase, int Percent, string? FileName, long BytesProcessed, long BytesTotal, string? ErrorMessage);
