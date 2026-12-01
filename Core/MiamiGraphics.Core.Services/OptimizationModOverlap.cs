using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services;

public static class OptimizationModOverlap
{
	private const string UpdateRpf = "update\\update.rpf";

	public static bool Touches(OptimizationCatalog catalog, IReadOnlyDictionary<string, int> picks, IEnumerable<string> writtenPaths)
	{
		HashSet<string> written = new HashSet<string>(writtenPaths.Select(Norm), StringComparer.OrdinalIgnoreCase);
		if (written.Count == 0 || picks.Count == 0)
		{
			return false;
		}
		foreach (var (text2, idx) in picks)
		{
			if (OptimizationCatalog.RetiredGroups.Contains(text2))
			{
				continue;
			}
			OptimizationGroup optimizationGroup = catalog.Find(text2);
			if ((object)optimizationGroup != null && optimizationGroup.Enabled && optimizationGroup.Methods.Contains("mod", StringComparer.OrdinalIgnoreCase))
			{
				OptimizationOption optimizationOption = optimizationGroup.OptionAt(idx);
				if ((object)optimizationOption != null && optimizationOption.FileEdits.Any((OptimizationFileEdit e) => IsUpdateRpf(e.Archive) && written.Contains(Norm(e.TargetPath))))
				{
					return true;
				}
			}
		}
		return false;
	}

	private static bool IsUpdateRpf(string archive)
	{
		return string.Equals((archive ?? "").Replace('/', '\\').Trim('\\'), "update\\update.rpf", StringComparison.OrdinalIgnoreCase);
	}

	private static string Norm(string p)
	{
		return (p ?? "").Replace('\\', '/').TrimStart('/');
	}
}
