using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record OptLayerResultDto(bool Success, string? Error, string? ErrorMessage, OptLayerStatsDto? Stats, long? Size = null, bool LeftForeign = false, List<string>? AlsoRemoved = null);
