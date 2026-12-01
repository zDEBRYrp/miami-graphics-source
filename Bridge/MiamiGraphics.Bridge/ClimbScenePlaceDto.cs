using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ClimbScenePlaceDto(string Id, string Label, string LabelEn, float[] Center, float Radius, float[] Eye, float[] Look, IReadOnlyList<ClimbPinDto> Pins, bool Ready);
