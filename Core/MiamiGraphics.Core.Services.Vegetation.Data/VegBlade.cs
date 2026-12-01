namespace MiamiGraphics.Core.Services.Vegetation.Data;

public sealed record VegBlade(uint Hash, string Model, string Texture, float[] Sheet, float[] Mean, long Instances);
