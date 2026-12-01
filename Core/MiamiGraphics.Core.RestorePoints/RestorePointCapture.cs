using System.Collections.Generic;

namespace MiamiGraphics.Core.RestorePoints;

public sealed record RestorePointCapture(RestorePointInfo Point, long AddedBytes, List<string> Pruned);
