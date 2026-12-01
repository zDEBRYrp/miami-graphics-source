using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FxPlanFireDto(int Targets, int Effects, IReadOnlyList<string> Missing);
