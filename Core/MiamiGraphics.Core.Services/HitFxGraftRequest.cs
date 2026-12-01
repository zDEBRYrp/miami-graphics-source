using System;
using System.Collections.Generic;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class HitFxGraftRequest
{
	public string PatchRootDirectory { get; init; } = "";

	public DiffManifest Manifest { get; init; }

	public string DonorReduxPath { get; init; } = "";

	public string? DonorCorePath { get; init; }

	public string? GtaRootPath { get; init; }

	public HashSet<string> GraftedTextures { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	public Dictionary<string, string> Aliases { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public SortedSet<string> Effects { get; } = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

	public List<string> Warnings { get; } = new List<string>();
}
