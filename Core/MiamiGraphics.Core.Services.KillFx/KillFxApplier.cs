using System.Collections.Generic;
using MiamiGraphics.Core.Injector;

namespace MiamiGraphics.Core.Services.KillFx;

public static class KillFxApplier
{
	public static string? Apply(string baseModsXml, IReadOnlyDictionary<string, string> killBlocks, out int replaced, out string? error)
	{
		Dictionary<string, string> dictionary = KillFxModifiers.OnlyKill(killBlocks);
		if (dictionary.Count == 0)
		{
			replaced = 0;
			error = null;
			return null;
		}
		return TimecycleModsMerger.MergeModsXml(baseModsXml, dictionary, out replaced, out error);
	}
}
