using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record MyOptScanDto(List<MyOptItemStatDto> Items, string? Error);
