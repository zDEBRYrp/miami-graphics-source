using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FxWorkMetaDto(string Id, string Name, long UpdatedAt, IReadOnlyList<string> Parts);
