using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public sealed record PedBone(int Index, string Name, ushort Tag, int Parent, Vector3 BindPosition)
{
	public Vector3 LocalTranslation { get; init; }

	public Quaternion LocalRotation { get; init; } = Quaternion.Identity;

	public Vector3 LocalScale { get; init; } = Vector3.One;
}
