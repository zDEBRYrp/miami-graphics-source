using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public sealed record MeshPart(int Geometry, int Id, int[] Triangles, Vector3 Min, Vector3 Max, int Vertices)
{
	public Vector3 Size => Max - Min;

	public Vector3 Center => (Min + Max) * 0.5f;
}
