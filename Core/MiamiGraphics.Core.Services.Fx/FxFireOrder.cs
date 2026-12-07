namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxFireOrder
{
	public string Effect { get; set; } = "";

	public string Target { get; set; } = "";

	public FxFireLook Look { get; set; } = new FxFireLook();

	public string? DonorKey { get; set; }
}
