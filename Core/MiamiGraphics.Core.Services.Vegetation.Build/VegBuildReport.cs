using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed class VegBuildReport
{
	public int Jobs { get; set; }

	public int Files { get; set; }

	public long Bytes { get; set; }

	public long SourceBytes { get; set; }

	public int Built { get; set; }

	public int Hits { get; set; }

	public int Unchanged { get; set; }

	public int SharedTail { get; set; }

	public int NotGreen { get; set; }

	public List<string> Missing { get; } = new List<string>();

	public List<string> Failed { get; } = new List<string>();

	public List<string> Rebuilt { get; } = new List<string>();

	public List<string> Skipped { get; } = new List<string>();

	public Dictionary<string, VegPartReport> Parts { get; } = VegParts.All.ToDictionary((string p) => p, (string _) => new VegPartReport(), StringComparer.Ordinal);

	public Dictionary<string, long> Counts { get; } = new Dictionary<string, long>(StringComparer.Ordinal);
}
