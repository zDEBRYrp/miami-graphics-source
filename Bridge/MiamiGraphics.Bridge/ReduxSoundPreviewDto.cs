using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ReduxSoundPreviewDto(string? Url, string? WeaponKey, List<string> Weapons, string? Error);
