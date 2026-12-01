using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.KillFx;

public sealed record KillFxInfo(string Status, IReadOnlyList<KillFxOccurrence> Occurrences, string? Body, IReadOnlyList<string> Looks, double[]? Color, string LensStatus);
