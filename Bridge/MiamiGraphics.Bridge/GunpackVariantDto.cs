using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunpackVariantDto(Guid Id, string GunpackId, string Name, string WeaponsRpfUrl, long WeaponsRpfSize, string WeaponsRpfSha256, string? PackZipUrl, long? PackZipSize, string? PackZipSha256, string? ManifestUrl, string? CoverUrl, bool IsDefault, int SortOrder, DateTime CreatedAt, DateTime UpdatedAt, Dictionary<string, VariantGunDto>? GunPreviews = null);
