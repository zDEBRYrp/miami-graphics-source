namespace MiamiGraphics.Bridge;

public sealed record ReticleWorkResultDto(bool Ok, string? Error, ReticleWorkDto? Work, string? ReplacedName = null);
