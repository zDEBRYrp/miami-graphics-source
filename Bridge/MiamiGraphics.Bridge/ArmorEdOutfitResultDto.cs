using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ArmorEdOutfitResultDto(bool Ok, string? Error, IReadOnlyList<ArmorEdBodyPartDto> Parts);
