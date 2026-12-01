using System.Collections.Generic;
using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record FxLivePackDto(JsonElement Pack, IReadOnlyDictionary<string, string> Tex, string Label, JsonElement? Donors = null);
