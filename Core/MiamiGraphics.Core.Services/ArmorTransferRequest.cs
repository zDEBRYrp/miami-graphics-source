using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class ArmorTransferRequest
{
	public string RecipientPatchRoot { get; init; } = "";

	public DiffManifest RecipientManifest { get; init; }

	public string DonorPatchRoot { get; init; } = "";
}
