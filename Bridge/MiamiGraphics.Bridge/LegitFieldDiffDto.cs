namespace MiamiGraphics.Bridge;

public sealed record LegitFieldDiffDto(string Owner, string Field, string CleanValue, string ModValue, double? DeltaPercent, bool IsRed);
