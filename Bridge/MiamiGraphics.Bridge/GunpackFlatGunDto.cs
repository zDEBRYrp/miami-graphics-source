using System;

namespace MiamiGraphics.Bridge;

public sealed record GunpackFlatGunDto(Guid Id, string GunpackId, string BaseName, string WeaponPrefix, string Category, string? DisplayName, string? GlbUrl, string? PreviewUrl);
