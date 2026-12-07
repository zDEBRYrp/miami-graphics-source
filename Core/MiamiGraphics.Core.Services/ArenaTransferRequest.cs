using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class ArenaTransferRequest
{
	public string RecipientPatchRoot { get; set; } = "";

	public DiffManifest RecipientManifest { get; set; }

	public string DonorPatchRoot { get; set; } = "";
}
