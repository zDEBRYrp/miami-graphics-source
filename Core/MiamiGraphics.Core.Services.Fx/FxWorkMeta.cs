using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed record FxWorkMeta(string Id, string Name, long UpdatedAt, IReadOnlyList<string> Parts);
