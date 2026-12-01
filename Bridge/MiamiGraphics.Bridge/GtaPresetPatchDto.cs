namespace MiamiGraphics.Bridge;

public sealed record GtaPresetPatchDto(string? Name = null, string? Description = null, string? Author = null, int? ExpectedFpsLow = null, int? ExpectedFpsHigh = null, string? BaselineHwLabel = null, bool? IsTournament = null, string? Status = null, int? ViewerPriority = null);
