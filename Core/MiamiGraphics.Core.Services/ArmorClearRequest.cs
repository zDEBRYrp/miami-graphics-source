using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class ArmorClearRequest
{
	public string RecipientPatchRoot { get; init; } = "";

	public DiffManifest RecipientManifest { get; init; }
}
