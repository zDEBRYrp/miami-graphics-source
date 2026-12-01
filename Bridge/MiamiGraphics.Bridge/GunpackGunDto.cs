using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunpackGunDto(Guid Id, string GunpackId, string BaseName, string WeaponPrefix, string Category, string? DisplayName, string? GlbUrl, string? PreviewUrl, List<string> Files, long SizeBytes, bool IsHidden, int SortOrder, DateTime CreatedAt);
