namespace MiamiGraphics.Core.StockReset;

public sealed record StockScanProgress(string Phase, int Done, int Total, long BytesDone, long BytesTotal);
