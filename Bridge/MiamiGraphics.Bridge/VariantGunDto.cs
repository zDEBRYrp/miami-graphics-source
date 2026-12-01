using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record VariantGunDto(string? Glb, string? Webp, string? DisplayName, string? Category, string? WeaponPrefix, List<string>? Files, long? SizeBytes, int? SortOrder);
