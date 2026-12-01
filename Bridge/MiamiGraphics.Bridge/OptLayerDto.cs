namespace MiamiGraphics.Bridge;

public sealed record OptLayerDto(string Id, string Group, string Kind, string Gain, bool Gameplay, int? TextureCap, bool Installed, bool Drift, bool Recommended, OptLayerStatsDto? Stats, OptLayerStatsDto? Estimate, long? EstimateSize);
