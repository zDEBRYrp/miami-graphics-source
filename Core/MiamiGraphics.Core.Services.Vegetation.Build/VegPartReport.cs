namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed class VegPartReport
{
	public int Files { get; set; }

	public long Bytes { get; set; }

	public int Missing { get; set; }

	public int SharedTail { get; set; }

	public int NotGreen { get; set; }

	public int Unchanged { get; set; }
}
