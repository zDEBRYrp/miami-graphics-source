namespace MiamiGraphics.Bridge;

public sealed record ArmorWorkDto(string Id, string Name, string CreatedAt, string UpdatedAt, ArmorWorkOriginDto Origin, ArmorWorkGendersDto Genders, int Gloss, string? CoverUrl, bool Installed, bool InstalledStale, string? PublishedId);
