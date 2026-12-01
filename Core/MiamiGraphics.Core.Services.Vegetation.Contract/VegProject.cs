namespace MiamiGraphics.Core.Services.Vegetation.Contract;

public sealed record VegProject(int Schema, string Name, VegFoliage Foliage, VegBushes Bushes, VegGrass Grass, VegFlowers Flowers);
