using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ArmorEdBodyResultDto(bool Ok, string? Error, IReadOnlyList<ArmorEdBodyPartDto> Parts, string? AnimUrl = null, IReadOnlyList<ArmorEdOutfitWornDto>? Outfit = null);
