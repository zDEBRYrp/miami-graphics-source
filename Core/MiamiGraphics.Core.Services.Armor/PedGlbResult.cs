using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class PedGlbResult
{
	public byte[] Glb { get; init; } = Array.Empty<byte>();

	public int Primitives { get; init; }

	public int Triangles { get; init; }

	public int DroppedTriangles { get; init; }

	public float[] Min { get; init; } = new float[3];

	public float[] Max { get; init; } = new float[3];

	public IReadOnlyList<string> Materials { get; init; } = Array.Empty<string>();

	public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();

	public int MissingDiffuse { get; init; }

	public bool Skinned { get; init; }

	public int UnweightedVertices { get; init; }
}
