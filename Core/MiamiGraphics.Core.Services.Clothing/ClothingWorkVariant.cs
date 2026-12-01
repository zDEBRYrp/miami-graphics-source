namespace MiamiGraphics.Core.Services.Clothing;

public sealed class ClothingWorkVariant
{
	public ClothingTarget Target { get; set; }

	public ClothingTarget Source { get; set; }

	public string Dir { get; set; }

	public bool ByLetter { get; set; }
}
