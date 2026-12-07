using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class PedGlbResult
{
	public byte[] Glb { get; set; } = Array.Empty<byte>();

	public int Primitives { get; set; }

	public int Triangles { get; set; }

	public int DroppedTriangles { get; set; }

	public float[] Min { get; set; } = new float[3];

	public float[] Max { get; set; } = new float[3];

	public IReadOnlyList<string> Materials { get; set; } = Array.Empty<string>();

	public IReadOnlyList<string> Notes { get; set; } = Array.Empty<string>();

	public int MissingDiffuse { get; set; }

	public bool Skinned { get; set; }

	public int UnweightedVertices { get; set; }
}
