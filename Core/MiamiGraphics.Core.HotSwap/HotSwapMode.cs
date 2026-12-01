namespace MiamiGraphics.Core.HotSwap;

public sealed class HotSwapMode
{
	public bool Enabled { get; set; }

	public string? GtaRoot { get; set; }

	public string? EnabledAtUtc { get; set; }

	public int Method { get; set; } = 1;

	public string? StoreRoot { get; set; }
}
