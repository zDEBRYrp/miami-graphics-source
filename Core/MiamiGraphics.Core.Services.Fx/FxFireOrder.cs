namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxFireOrder
{
	public string Effect { get; init; } = "";

	public string Target { get; init; } = "";

	public FxFireLook Look { get; init; } = new FxFireLook();

	public string? DonorKey { get; init; }
}
