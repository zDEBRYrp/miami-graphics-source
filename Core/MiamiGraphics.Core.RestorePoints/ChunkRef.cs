namespace MiamiGraphics.Core.RestorePoints;

public readonly record struct ChunkRef(long Offset, int Length, string Sha256);
