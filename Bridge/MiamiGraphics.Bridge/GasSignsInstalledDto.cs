using System.Collections.Generic;
using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record GasSignsInstalledDto(string InstalledAt, IReadOnlyDictionary<string, JsonElement> Brands);
