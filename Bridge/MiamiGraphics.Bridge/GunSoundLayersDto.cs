using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunSoundLayersDto(string WeaponKey, string Mode, string? Field, bool IsAuto, List<GunSoundLayerDto> Layers, List<string> SharedWith, string? Error = null);
