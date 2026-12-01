namespace MiamiGraphics.Bridge;

public sealed record UserMapResultDto(bool Ok, string? Error, UserMapDto? Map);
