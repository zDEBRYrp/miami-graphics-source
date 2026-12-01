namespace MiamiGraphics.Bridge;

public sealed record RollbackReturnPrepareDto(bool Ok, string? Reason, string? Message, long NeedBytes, long FreeBytes, string? Drive);
