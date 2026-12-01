using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FlagConflictDto(string Where, string Pack, string Path, IReadOnlyList<string> Files);
