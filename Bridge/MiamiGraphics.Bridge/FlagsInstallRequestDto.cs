using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FlagsInstallRequestDto(string Name, string? WorkId, string RecipeHash, IReadOnlyList<FlagEncodeItemDto> Items);
