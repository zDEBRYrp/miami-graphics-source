using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ClimbSetDto(string RelPath, string? Profile, bool Ours, IReadOnlyList<string> Models, bool PlacesKnown);
