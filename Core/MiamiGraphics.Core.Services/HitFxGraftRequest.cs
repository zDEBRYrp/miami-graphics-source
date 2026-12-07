using System;
using System.Collections.Generic;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class HitFxGraftRequest
{
	public string PatchRootDirectory { get; set; } = "";

	public DiffManifest Manifest { get; set; }

	public string DonorReduxPath { get; set; } = "";

	public string? DonorCorePath { get; set; }

	public string? GtaRootPath { get; set; }

	public HashSet<string> GraftedTextures { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> Aliases { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public SortedSet<string> Effects { get; } = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

	public List<string> Warnings { get; } = new List<string>();
}
