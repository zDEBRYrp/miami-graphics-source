using System.Collections.Generic;

namespace MiamiGraphics.Core.Parser;

public sealed class CoverModelStats
{
	public int TopVerts { get; set; }

	public int TotalVerts { get; set; }

	public bool NoHigh { get; set; }

	public float LodDistHigh { get; set; }

	public int CollisionPrims { get; set; }

	public float CollisionVolume { get; set; }

	public CoverTexStats Textures { get; set; } = new CoverTexStats();

	public List<string> SeeThrough { get; set; } = new List<string>();

	public float SizeX { get; set; }

	public float SizeY { get; set; }

	public float SizeZ { get; set; }

	public List<string> Shaders { get; set; } = new List<string>();

	public bool HasCollision => CollisionPrims > 0;

	public int MaxEmbeddedTexture => Textures.MaxSide;

	public override string ToString()
	{
		return $"верш {TopVerts}{(NoHigh ? " (без High)" : "")}/{TotalVerts} H{LodDistHigh:0.#}, {SizeX:0.0}x{SizeY:0.0}x{SizeZ:0.0}м, колл {CollisionPrims} {CollisionVolume:0.##}м³, тек {Textures}{((SeeThrough.Count > 0) ? (" насквозь [" + string.Join(",", SeeThrough) + "]") : "")}";
	}
}
