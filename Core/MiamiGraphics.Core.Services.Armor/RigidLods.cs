namespace MiamiGraphics.Core.Services.Armor;

public sealed class RigidLods
{
	public bool High { get; init; } = true;

	public bool Med { get; init; } = true;

	public bool Low { get; init; } = true;

	public RigidMesh? LowMesh { get; init; }

	public static RigidLods All { get; } = new RigidLods();
}
