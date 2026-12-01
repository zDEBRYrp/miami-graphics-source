namespace MiamiGraphics.Core.Services.Armor;

public sealed record SimplifyResult(float[] Verts, int[] Tris, int[] Source)
{
	public int TriangleCount => Tris.Length / 3;
}
