using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public sealed record VegFlowers(string Mode, IReadOnlyList<string> Kinds, int Share, IReadOnlyList<string> Areas);
