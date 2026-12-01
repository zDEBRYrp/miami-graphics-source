namespace MiamiGraphics.Bridge;

public sealed record MappingWorkResultDto(bool Ok, string? Error, MappingWorkDto? Work);
