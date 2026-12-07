using System.Collections.Generic;
using MiamiGraphics.Core.Services.Vegetation.Dlc;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public sealed record VegetationBuildResult(IReadOnlyList<VegetationPayloadEntry> Entries, VegBuildReport Report, IReadOnlyDictionary<string, VegManifestEntry> Manifest, double Seconds)
{
	public IReadOnlyDictionary<string, string> Sources { get; set; } = new Dictionary<string, string>();

	public double ThroughputMBps { get; set; }
}
