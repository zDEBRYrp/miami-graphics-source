using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record OptimizationResolutionDto(IReadOnlyDictionary<string, int?> Selections, IReadOnlyList<string> UnmappedKeys, IReadOnlyList<string> CustomGroups, IReadOnlyDictionary<string, string>? Markers = null);
