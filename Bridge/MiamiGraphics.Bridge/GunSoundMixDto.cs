using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunSoundMixDto(GunSoundMixLayerDto? Main = null, List<GunSoundMixLayerDto>? Layers = null, GunSoundMixBusDto? Bus = null);
