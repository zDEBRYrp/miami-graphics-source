namespace MiamiGraphics.Core.Services.Roads;

public sealed class RoadMarkingsLook
{
	public RoadMarkingLook Yellow { get; set; } = new RoadMarkingLook();

	public RoadMarkingLook White { get; set; } = new RoadMarkingLook();

	public bool KerbsFollow { get; set; } = true;
}
