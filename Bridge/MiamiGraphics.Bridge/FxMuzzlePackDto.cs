using System.Collections.Generic;
using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record FxMuzzlePackDto(JsonElement Fx, IReadOnlyDictionary<string, string> Tex, IReadOnlyList<string> Flashes, IReadOnlyList<string> Smokes, IReadOnlyList<string> Shells, IReadOnlyDictionary<string, FxMuzzleWeaponDto> Weapons, string Label);
