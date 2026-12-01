namespace MiamiGraphics.Core.Injector;

public sealed record RpfCheck(bool IsRpf7, RpfTocMode Declared, RpfTocMode Actual, uint EntriesCount, bool GameCanRead, string Detail);
