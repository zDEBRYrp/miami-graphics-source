namespace MiamiGraphics.Core.Services.OptLayers;

public sealed record OptLayerStats(int Files, int Changed, int Kept, int Skipped, int Instances, long BytesBefore, long BytesAfter);
