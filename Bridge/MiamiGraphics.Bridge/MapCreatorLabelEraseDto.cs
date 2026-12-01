using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record MapCreatorLabelEraseDto(List<float[]> Hulls, float Z0, float Z1);
