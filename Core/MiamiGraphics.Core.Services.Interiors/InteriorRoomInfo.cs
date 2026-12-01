namespace MiamiGraphics.Core.Services.Interiors;

public sealed class InteriorRoomInfo
{
	public string Name { get; set; } = "";

	public float[] Min { get; set; } = new float[3];

	public float[] Max { get; set; } = new float[3];
}
