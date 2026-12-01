using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class VegSceneResult
{
	public string Id { get; set; } = "";

	public string Dir { get; set; } = "";

	public string Key { get; set; } = "";

	public bool FromCache { get; set; }

	public double Seconds { get; set; }

	public long Bytes { get; set; }

	public int Files { get; set; }

	public int SourceFiles { get; set; }

	public long SourceBytes { get; set; }

	public int Entities { get; set; }

	public int PlaceEntities { get; set; }

	public int HorizonEntities { get; set; }

	public int Archetypes { get; set; }

	public int Textures { get; set; }

	public int Batches { get; set; }

	public long Instances { get; set; }

	public int Swaps { get; set; }

	public long TextureVram { get; set; }

	public SortedDictionary<string, int> Roles { get; set; } = new SortedDictionary<string, int>(StringComparer.Ordinal);

	public List<string> Missing { get; set; } = new List<string>();
}
