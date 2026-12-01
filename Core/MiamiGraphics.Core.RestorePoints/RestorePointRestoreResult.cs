using System.Collections.Generic;

namespace MiamiGraphics.Core.RestorePoints;

public sealed record RestorePointRestoreResult(List<string> Restored, string? SafetyPointId);
