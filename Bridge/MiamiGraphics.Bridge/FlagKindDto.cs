using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FlagKindDto(string Id, string Sheet, int W, int H, int Levels, string Group, int Count, bool Big, IReadOnlyList<string> Files, bool InDictionary);
