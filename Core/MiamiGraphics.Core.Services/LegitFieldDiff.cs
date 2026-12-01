namespace MiamiGraphics.Core.Services;

public sealed class LegitFieldDiff
{
	public string Owner { get; set; } = "";

	public string Field { get; set; } = "";

	public string CleanValue { get; set; } = "";

	public string ModValue { get; set; } = "";

	public double? DeltaPercent { get; set; }

	public bool IsRed { get; set; }

	public string? AddedItemName { get; set; }

	public string? DeletedItemName { get; set; }
}
