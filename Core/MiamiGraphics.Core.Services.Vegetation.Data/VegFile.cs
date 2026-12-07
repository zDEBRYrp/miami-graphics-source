using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Data;

public sealed class VegFile
{
	public required string Name { get; set; }

	public required string At { get; set; }

	public string? District { get; set; }

	public string? Zone { get; set; }

	public VegKind Kinds { get; set; }

	public string? Species { get; set; }

	public IReadOnlyList<string> Leaves { get; set; } = Array.Empty<string>();

	public IReadOnlyList<string> Cards { get; set; } = Array.Empty<string>();

	public IReadOnlyList<string> Hedge { get; set; } = Array.Empty<string>();

	public IReadOnlyList<string> HedgePalettes { get; set; } = Array.Empty<string>();

	public IReadOnlyList<VegGreenTexture> Green { get; set; } = Array.Empty<VegGreenTexture>();

	public IReadOnlyList<string> Lawns { get; set; } = Array.Empty<string>();

	public IReadOnlyList<string> Palettes { get; set; } = Array.Empty<string>();

	public IReadOnlyList<string> Plants { get; set; } = Array.Empty<string>();

	public VegPlace? Place { get; set; }

	public string Archive => VegetationInventory.SplitAt(At).Archive;

	public string PathInArchive => VegetationInventory.SplitAt(At).Path;

	public bool Has(VegKind kind)
	{
		return (Kinds & kind) == kind;
	}

	public override string ToString()
	{
		return $"{Name} [{Kinds}] {District ?? "-"}";
	}
}
