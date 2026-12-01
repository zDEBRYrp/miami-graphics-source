using System;
using System.Collections.Generic;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class TracerCustomizationRequest
{
	public TracerScenario Scenario { get; init; }

	public string PatchRootDirectory { get; init; } = "";

	public DiffManifest Manifest { get; init; }

	public string GtaRootPath { get; init; } = "";

	public byte Red { get; init; }

	public byte Green { get; init; }

	public byte Blue { get; init; }

	public string? ModelDirectory { get; init; }

	public string? DonorReduxPath { get; init; }

	public bool InjectDonorBlood { get; init; }

	public bool UseCleanBaseline { get; init; }

	public bool IncludeQualityVariants { get; init; }

	public bool OverrideColorWithPicker { get; init; }

	public bool ShowOwnTracers { get; init; }

	public bool TracersOnly { get; init; }

	public bool NoWholeCoreFallback { get; init; }

	public bool GraftApplied { get; set; }

	public HashSet<string> GraftedTextures { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
}
