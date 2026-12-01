using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record WorldLookInstallRequestDto(string Kind, string? Name, string RecipeHash, IReadOnlyList<WorldLookEditDto> Items);
