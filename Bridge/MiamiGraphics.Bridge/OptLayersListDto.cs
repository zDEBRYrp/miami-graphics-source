using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record OptLayersListDto(List<OptLayerDto> Layers, string Tier, string? Reason, string? GpuName, int VramMb, string? Error);
