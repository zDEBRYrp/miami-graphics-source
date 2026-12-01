namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxMuzzleView
{
	public FxMuzzleFlash Flash { get; set; } = new FxMuzzleFlash();

	public FxMuzzleSmoke Smoke { get; set; } = new FxMuzzleSmoke();

	public string? Shell { get; set; }
}
