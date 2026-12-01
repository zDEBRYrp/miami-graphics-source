namespace MiamiGraphics.Core.HotSwap;

public sealed class HotSwapBinding
{
	public string? Root { get; set; }

	public int Method { get; set; } = 1;

	public string? BoundAtUtc { get; set; }
}
