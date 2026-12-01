using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record WorldLookInstalledDto(string? Name, string? RecipeHash, string InstalledAt, IReadOnlyList<string> Targets);
