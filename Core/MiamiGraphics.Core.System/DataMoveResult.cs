namespace MiamiGraphics.Core.System;

public sealed record DataMoveResult(bool Success, string EffectiveRoot, long MovedBytes, bool SourceRemoved, string? ErrorMessage);
