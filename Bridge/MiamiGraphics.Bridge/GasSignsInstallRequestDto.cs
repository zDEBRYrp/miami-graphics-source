using System.Collections.Generic;
using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record GasSignsInstallRequestDto(IReadOnlyDictionary<string, JsonElement> Brands, IReadOnlyList<GasSignPlaqueDto> Plaques);
