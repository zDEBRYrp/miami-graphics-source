using System;
using System.Collections.Generic;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public sealed class TracerCustomizationRequest
{
	public TracerScenario Scenario { get; set; }

	public string PatchRootDirectory { get; set; } = "";

	public DiffManifest Manifest { get; set; }

	public string GtaRootPath { get; set; } = "";

	public byte Red { get; set; }

	public byte Green { get; set; }

	public byte Blue { get; set; }

	public string? ModelDirectory { get; set; }

	public string? DonorReduxPath { get; set; }

	public bool InjectDonorBlood { get; set; }

	public bool UseCleanBaseline { get; set; }

	public bool IncludeQualityVariants { get; set; }

	public bool OverrideColorWithPicker { get; set; }

	public bool ShowOwnTracers { get; set; }

	public bool TracersOnly { get; set; }

	public bool NoWholeCoreFallback { get; set; }

	public bool GraftApplied { get; set; }

	public HashSet<string> GraftedTextures { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
}
