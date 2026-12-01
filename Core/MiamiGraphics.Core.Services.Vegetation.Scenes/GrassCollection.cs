using System;
using System.Collections.Generic;
using System.IO;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public sealed class GrassCollection
{
	public List<VegGrassBatchJson> Batches { get; } = new List<VegGrassBatchJson>();

	public MemoryStream Instances { get; } = new MemoryStream();

	public SortedDictionary<string, uint> Models { get; } = new SortedDictionary<string, uint>(StringComparer.Ordinal);

	public List<string> Missing { get; } = new List<string>();

	public long Count => Instances.Length / 16;
}
