using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record OptimizationCatalogDto(IReadOnlyList<OptimizationGroupDto> Groups, IReadOnlyList<string> Problems);
