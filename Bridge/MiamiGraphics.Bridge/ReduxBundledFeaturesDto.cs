using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ReduxBundledFeaturesDto(bool FastJoin, bool GreenZone, bool Zalazy, bool CustomMinimap, bool Gps = false, IReadOnlyList<string>? TweakFiles = null, IReadOnlyList<string>? TweakEffects = null);
