using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Vegetation.Data;

public sealed class VegFile
{
	public required string Name { get; init; }

	public required string At { get; init; }

	public string? District { get; init; }

	public string? Zone { get; init; }

	public VegKind Kinds { get; init; }

	public string? Species { get; init; }

	public IReadOnlyList<string> Leaves { get; init; } = Array.Empty<string>();

	public IReadOnlyList<string> Cards { get; init; } = Array.Empty<string>();

	public IReadOnlyList<string> Hedge { get; init; } = Array.Empty<string>();

	public IReadOnlyList<string> HedgePalettes { get; init; } = Array.Empty<string>();

	public IReadOnlyList<VegGreenTexture> Green { get; init; } = Array.Empty<VegGreenTexture>();

	public IReadOnlyList<string> Lawns { get; init; } = Array.Empty<string>();

	public IReadOnlyList<string> Palettes { get; init; } = Array.Empty<string>();

	public IReadOnlyList<string> Plants { get; init; } = Array.Empty<string>();

	public VegPlace? Place { get; init; }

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
