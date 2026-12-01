using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record WaterEdSceneDto(ClimbScenePlaceDto Place, ClimbSceneDto Scene, string Body, List<WaterEdQuadDto> Quads, WaterEdFogDto? Fog);
