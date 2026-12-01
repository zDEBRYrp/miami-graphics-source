namespace MiamiGraphics.Bridge;

public sealed record WaterEdProjectDto(WaterEdLookDto Sea, WaterEdLookDto Lakes, WaterEdLookDto Swamp, bool Cayo, double WaveHeight, double? WaveDirection, double Calm, double? Refraction, double Ripple, double OceanFoam, double BoatFoam, double Specular, double Reflection);
