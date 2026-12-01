namespace MiamiGraphics.Core.StockReset;

public sealed record StockScanTotals(int Files, int Stock, int Checked, int Modified, int Missing, int ExtraUnits, int ExtraFiles, long ExtraBytes, int MgOwn, int Ignored, int Unknown, int Links);
