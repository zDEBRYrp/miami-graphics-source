using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record OptimizationGroupDto(string Key, string Style, string Title, string Description, string IconUrl, int ResetIndex, bool Beta, IReadOnlyList<OptimizationOptionDto> Options, IReadOnlyList<string> Methods);
