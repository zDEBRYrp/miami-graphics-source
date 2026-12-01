using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record WeaponDefaultsDto(string State, string? Weapon, IReadOnlyList<WeaponDefaultsPointDto> Points);
