using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public sealed record FxHitClone(string Tag, string Source, string Name, FxHitLayer Layer)
{
	public IReadOnlyList<FxHitExtra> Extras { get; init; } = Array.Empty<FxHitExtra>();
}
