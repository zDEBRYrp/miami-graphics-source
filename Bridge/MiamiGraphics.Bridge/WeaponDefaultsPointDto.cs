using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record WeaponDefaultsPointDto(string Bone, string Kind, IReadOnlyList<WeaponDefaultsComponentDto> Components, string? Chosen);
