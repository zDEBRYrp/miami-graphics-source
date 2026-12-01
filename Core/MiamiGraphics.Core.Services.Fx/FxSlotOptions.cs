namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxSlotOptions
{
	public bool Lab { get; init; }

	public bool OwnHiddenAllowed { get; init; }

	public string? CacheDir { get; init; }

	public string Where { get; init; } = "";
}
