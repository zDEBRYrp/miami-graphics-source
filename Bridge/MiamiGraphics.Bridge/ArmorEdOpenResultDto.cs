namespace MiamiGraphics.Bridge;

public sealed record ArmorEdOpenResultDto(bool Ok, string? Error, string? SourceKey, string? Title, ArmorEdGendersDto? Genders);
