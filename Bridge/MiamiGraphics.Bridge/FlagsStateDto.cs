using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FlagsStateDto(string Game, string? Message, bool BaseModified, IReadOnlyList<FlagKindDto> Kinds, IReadOnlyList<FlagLibDto> Library, FlagsInstalledDto? Installed, IReadOnlyList<FlagConflictDto> Conflicts);
