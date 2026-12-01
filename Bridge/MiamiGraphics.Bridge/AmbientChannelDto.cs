using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record AmbientChannelDto(string Id, string Group, int Level, string State, int Targets, int Own, int Reached, IReadOnlyList<string> Categories, string? Tweak);
