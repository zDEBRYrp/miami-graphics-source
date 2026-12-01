using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GtaCopiesDto(List<GtaCopyDto> Copies, string? SelectedPath);
