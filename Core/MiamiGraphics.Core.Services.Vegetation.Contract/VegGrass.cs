using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public sealed record VegGrass(string Scope, VegGrassLook All, IReadOnlyDictionary<string, VegGrassLook> Areas);
