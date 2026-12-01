using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FlagsInstalledDto(string? WorkId, string Name, string? RecipeHash, string InstalledAt, IReadOnlyList<string> Sheets);
