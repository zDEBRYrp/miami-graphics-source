namespace MiamiGraphics.Bridge;

public sealed record OptLayerStatsDto(int Files, int Changed, int Kept, int Skipped, int Instances, long BytesBefore, long BytesAfter);
