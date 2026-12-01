namespace MiamiGraphics.Bridge;

public sealed record FireWorkResultDto(bool Ok, string? Error, string? Id, string? ReplacedName = null);
