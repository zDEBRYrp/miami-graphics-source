using System;

namespace MiamiGraphics.Core.Services.OptLayers;

public sealed class OptLayerRecord
{
	public string Id { get; set; } = "";

	public bool Installed { get; set; }

	public DateTime? InstalledAt { get; set; }

	public string? Sha256 { get; set; }

	public bool FromBase { get; set; }

	public string? OriginalSha256 { get; set; }

	public OptLayerStats? Stats { get; set; }

	public OptLayerStats? Estimate { get; set; }

	public string? EstimateStamp { get; set; }

	public long? EstimateSize { get; set; }
}
