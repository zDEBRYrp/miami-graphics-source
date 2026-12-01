using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunScaleStateDto(float PackScale, Dictionary<string, float> PerGun);
