using System.Collections.Generic;
using System.Linq;
using MiamiGraphics.Core.Services.Vegetation.Contract;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed class VegetationPlan
{
	public required VegProject Project { get; init; }

	public required string Signature { get; init; }

	public required VegLooks Looks { get; init; }

	public required IReadOnlyList<VegJob> Jobs { get; init; }

	public required IReadOnlyList<VegJob> Missing { get; init; }

	public bool IsEmpty => Jobs.Count == 0;

	public IReadOnlyDictionary<string, int> PartCounts => VegParts.All.ToDictionary((string p) => p, (string p) => Jobs.Count((VegJob j) => j.Parts.Contains(p)));
}
