using System;
using System.Collections.Generic;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class TracerMixRequest
{
	public string PatchRootDirectory { get; set; } = "";

	public DiffManifest Manifest { get; set; }

	public string? GtaRootPath { get; set; }

	public List<TracerMixDonor> Donors { get; } = new List<TracerMixDonor>();

	public Dictionary<string, TracerMixDonorResult> Results { get; } = new Dictionary<string, TracerMixDonorResult>(StringComparer.Ordinal);
}
