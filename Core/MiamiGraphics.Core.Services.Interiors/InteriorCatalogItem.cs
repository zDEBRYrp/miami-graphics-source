namespace MiamiGraphics.Core.Services.Interiors;

public sealed class InteriorCatalogItem
{
	public string A { get; set; } = "";

	public string Cat { get; set; } = "";

	public float[] Min { get; set; } = new float[3];

	public float[] Max { get; set; } = new float[3];

	public float LodDist { get; set; }
}
