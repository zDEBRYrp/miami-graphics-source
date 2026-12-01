using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Billboards;

public sealed record BbQuad(int Level, string File, string At, uint? Model, int Geo, string Tex, IReadOnlyList<int[]> Tris, double[] Uv)
{
	public IReadOnlyList<double[]>? Uvs { get; init; }

	public int Lod { get; init; }
}
