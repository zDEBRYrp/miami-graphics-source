namespace MiamiGraphics.Bridge;

public sealed record DataMoveProgressDto(string Phase, int Percent, string? FileName, long BytesProcessed, long BytesTotal, string? ErrorMessage);
