namespace MiamiGraphics.Bridge;

public sealed record PlayerWorkResultDto(bool Ok, string? Error, string? Id, string? ReplacedName = null);
