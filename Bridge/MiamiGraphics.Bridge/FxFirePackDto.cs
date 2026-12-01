using System.Collections.Generic;
using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record FxFirePackDto(JsonElement Fx, IReadOnlyDictionary<string, string> Tex, IReadOnlyDictionary<string, List<string>> Targets, string Label);
