namespace MiamiGraphics.Core.PcDiag;

public sealed record HeavyProcessInfo(string Key, string DisplayName, int Count, long WorkingSetBytes);
