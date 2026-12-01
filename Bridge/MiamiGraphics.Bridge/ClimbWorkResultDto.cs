namespace MiamiGraphics.Bridge;

public sealed record ClimbWorkResultDto(bool Ok, string? Error, ClimbWorkDto? Work, string? ReplacedName = null);
