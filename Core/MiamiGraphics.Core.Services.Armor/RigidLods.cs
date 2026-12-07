namespace MiamiGraphics.Core.Services.Armor;

public sealed class RigidLods
{
	public bool High { get; set; } = true;

	public bool Med { get; set; } = true;

	public bool Low { get; set; } = true;

	public RigidMesh? LowMesh { get; set; }

	public static RigidLods All { get; } = new RigidLods();
}
