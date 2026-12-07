namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxSlotOptions
{
	public bool Lab { get; set; }

	public bool OwnHiddenAllowed { get; set; }

	public string? CacheDir { get; set; }

	public string Where { get; set; } = "";
}
