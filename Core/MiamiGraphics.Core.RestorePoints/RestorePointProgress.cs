namespace MiamiGraphics.Core.RestorePoints;

public sealed record RestorePointProgress(string Phase, string? File, long BytesDone, long BytesTotal);
