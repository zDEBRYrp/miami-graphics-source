using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.OptLayers;

public sealed record OptLayerOutcome(bool Success, OptLayerError? Error, string? Subject, OptLayerStats? Stats, bool LeftForeign = false, IReadOnlyList<string>? AlsoRemoved = null);
