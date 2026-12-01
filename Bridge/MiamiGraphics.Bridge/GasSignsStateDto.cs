using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GasSignsStateDto(string Game, string? Message, IReadOnlyList<GasSignBrandDto> Brands, GasSignsInstalledDto? Installed, IReadOnlyList<string> Missing, IReadOnlyList<string> Modified);
