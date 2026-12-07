using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public sealed record PedBone(int Index, string Name, ushort Tag, int Parent, Vector3 BindPosition)
{
	public Vector3 LocalTranslation { get; set; }

	public Quaternion LocalRotation { get; set; } = Quaternion.Identity;

	public Vector3 LocalScale { get; set; } = Vector3.One;
}
