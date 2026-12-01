using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ClimbsApplyResultDto(bool Ok, string? Error, int FrontCopies = 0, int RemovedPlaces = 0, IReadOnlyList<string>? Notes = null);
