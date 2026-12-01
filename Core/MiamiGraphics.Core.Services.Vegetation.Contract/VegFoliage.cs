using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public sealed record VegFoliage(bool Tint, VegLook Look, int Density, IReadOnlyDictionary<string, string> Species);
