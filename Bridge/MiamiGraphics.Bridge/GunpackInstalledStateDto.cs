using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunpackInstalledStateDto(string? ActiveGunpackId, string? ActiveGunpackName, string? WeaponsRpfSha256, DateTime? InstalledAt, string Kind = "standard", IReadOnlyList<GunpackLayerDto>? Layers = null);
