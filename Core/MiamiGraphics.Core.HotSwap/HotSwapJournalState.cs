namespace MiamiGraphics.Core.HotSwap;

public sealed class HotSwapJournalState
{
	public HotSwapPhase Phase { get; set; }

	public string? UpdatedAtUtc { get; set; }

	public int? GamePid { get; set; }
}
