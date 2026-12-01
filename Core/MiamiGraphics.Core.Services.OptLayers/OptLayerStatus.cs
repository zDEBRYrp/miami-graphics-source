namespace MiamiGraphics.Core.Services.OptLayers;

public sealed record OptLayerStatus(OptLayerDef Def, bool Installed, bool Drift, OptLayerStats? Stats, OptLayerStats? Estimate, long? EstimateSize);
