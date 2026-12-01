namespace MiamiGraphics.Bridge;

public sealed record DataMoveResultDto(bool Success, string EffectiveRoot, long MovedBytes, bool SourceRemoved, string? ErrorMessage);
