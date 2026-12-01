using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed record VegLeafEdit(IReadOnlyList<string> Textures, string Group, string? Species);
