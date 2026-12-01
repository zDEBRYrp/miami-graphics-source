namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxCoreInfo
{
	public string Path { get; init; } = "";

	public string Kind { get; init; } = "";

	public bool Ok { get; init; }

	public bool DonorOk { get; init; }

	public int Slots { get; init; }

	public string? Note { get; init; }
}
