namespace MiamiGraphics.Bridge;

public sealed record WaterEdStateDto(string? Error, WaterEdProjectDto? Applied, string? AppliedName, bool Intact, int?[] BaseAlpha, double[][] Refs, WaterEdTuneDto? Tune, string? Bump, string? Bump2, string? Foam, bool VanillaKnown, bool HasCayo, int Weathers);
