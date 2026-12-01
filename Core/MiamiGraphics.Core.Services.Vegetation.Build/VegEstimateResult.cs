using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed record VegEstimateResult(int Files, long Bytes, long PackBytes, long DiskBytes, double Seconds, bool Unchanged, IReadOnlyList<VegEstimatePart> Parts, IReadOnlyList<string> Warnings)
{
	public int Cached { get; init; }

	public int Missing { get; init; }

	public int PacksNeeded { get; init; }

	public int PacksAvailable { get; init; }

	public double CapShare { get; init; }
}
