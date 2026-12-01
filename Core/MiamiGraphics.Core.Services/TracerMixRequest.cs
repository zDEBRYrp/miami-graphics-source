using System;
using System.Collections.Generic;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class TracerMixRequest
{
	public string PatchRootDirectory { get; init; } = "";

	public DiffManifest Manifest { get; init; }

	public string? GtaRootPath { get; init; }

	public List<TracerMixDonor> Donors { get; } = new List<TracerMixDonor>();

	public Dictionary<string, TracerMixDonorResult> Results { get; } = new Dictionary<string, TracerMixDonorResult>(StringComparer.Ordinal);
}
