using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.OptLayers;

public sealed record OptLayerAdvice(OptLayerTier Tier, IReadOnlyList<string> Layers, string? Reason);
