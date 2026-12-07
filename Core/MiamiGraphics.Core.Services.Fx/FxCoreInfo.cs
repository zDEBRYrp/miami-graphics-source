namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxCoreInfo
{
	public string Path { get; set; } = "";

	public string Kind { get; set; } = "";

	public bool Ok { get; set; }

	public bool DonorOk { get; set; }

	public int Slots { get; set; }

	public string? Note { get; set; }
}
