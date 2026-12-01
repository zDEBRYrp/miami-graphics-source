using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record MyOptListDto(List<MyOptRecipeDto> Recipes, string? InstalledId);
