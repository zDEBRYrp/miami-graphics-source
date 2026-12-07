using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed record VegEstimateResult(int Files, long Bytes, long PackBytes, long DiskBytes, double Seconds, bool Unchanged, IReadOnlyList<VegEstimatePart> Parts, IReadOnlyList<string> Warnings)
{
	public int Cached { get; set; }

	public int Missing { get; set; }

	public int PacksNeeded { get; set; }

	public int PacksAvailable { get; set; }

	public double CapShare { get; set; }
}
