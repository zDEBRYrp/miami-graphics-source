using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class ArmorClearRequest
{
	public string RecipientPatchRoot { get; set; } = "";

	public DiffManifest RecipientManifest { get; set; }
}
