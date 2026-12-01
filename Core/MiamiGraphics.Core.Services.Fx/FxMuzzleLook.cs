namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxMuzzleLook
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public FxMuzzleFlash Flash { get; set; } = new FxMuzzleFlash();

	public string Alt { get; set; } = "look";

	public FxMuzzleLight Light { get; set; } = new FxMuzzleLight();

	public FxMuzzleSmoke Smoke { get; set; } = new FxMuzzleSmoke();

	public string? Shell { get; set; }

	public string Fp { get; set; } = "same";

	public FxMuzzleView? FpView { get; set; }
}
