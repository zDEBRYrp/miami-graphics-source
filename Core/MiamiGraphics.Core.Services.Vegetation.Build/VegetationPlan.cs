using System.Collections.Generic;
using System.Linq;
using MiamiGraphics.Core.Services.Vegetation.Contract;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed class VegetationPlan
{
	public required VegProject Project { get; set; }

	public required string Signature { get; set; }

	public required VegLooks Looks { get; set; }

	public required IReadOnlyList<VegJob> Jobs { get; set; }

	public required IReadOnlyList<VegJob> Missing { get; set; }

	public bool IsEmpty => Jobs.Count == 0;

	public IReadOnlyDictionary<string, int> PartCounts => VegParts.All.ToDictionary((string p) => p, (string p) => Enumerable.Count(Jobs, (VegJob j) => j.Parts.Contains(p)));
}
