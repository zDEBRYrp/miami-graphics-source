using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record MapCreatorStrokeDto(string Color, float Width, bool AboveLabels, List<float> Points, bool Filled = false, int Order = 0, bool Triangles = false, float? Z = null, float? Alpha = null);
