using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record PreviewStageDto(string? Main, Dictionary<string, string>? Variants, string? Skipped, string? Error);
