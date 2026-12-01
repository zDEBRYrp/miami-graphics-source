using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services;

public sealed record OptimizationGroup(string Key, string Style, IReadOnlyList<string> Methods, int ResetIndex, IReadOnlyList<string> GenCompatibility, IReadOnlyList<string> Tiers, int Position, bool Beta, bool Enabled, string IconUrl, IReadOnlyDictionary<string, string> Title, IReadOnlyDictionary<string, string> Description, IReadOnlyList<OptimizationOption> Options)
{
	public bool TouchesSettings => Methods.Contains("setting", StringComparer.OrdinalIgnoreCase);

	public bool SupportsGeneration(string generation)
	{
		if (GenCompatibility.Count != 0)
		{
			return GenCompatibility.Contains(generation, StringComparer.OrdinalIgnoreCase);
		}
		return true;
	}

	public bool AvailableForTier(string? tier)
	{
		if (Tiers.Count != 0)
		{
			if (tier != null)
			{
				return Tiers.Contains(tier, StringComparer.OrdinalIgnoreCase);
			}
			return false;
		}
		return true;
	}

	public OptimizationOption? OptionAt(int idx)
	{
		return Options.FirstOrDefault((OptimizationOption o) => o.Idx == idx);
	}
}
