using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MiamiGraphics.Core.Injector;

namespace MiamiGraphics.Core.Services;

public static class TimecycleStockRestore
{
	public sealed record Plan(List<string> Delete, List<(string Path, string TweakId)> KeptOwned);

	public static Plan Decide(IEnumerable<string> livePaths, ICollection<string> inClean, IReadOnlyDictionary<string, string> ownedBy, Func<string, bool> hasBaseStock, bool overRedux)
	{
		List<string> list = new List<string>();
		List<(string, string)> list2 = new List<(string, string)>();
		if (inClean.Count == 0)
		{
			return new Plan(list, list2);
		}
		HashSet<string> hashSet = new HashSet<string>(inClean.Select(Norm), StringComparer.OrdinalIgnoreCase);
		foreach (string item in livePaths.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			string text = Norm(item);
			if (!hashSet.Contains(text) && !text.Contains(".rpf/", StringComparison.OrdinalIgnoreCase) && !TimecycleModsMerger.IsModsFile(Path.GetFileName(text.Replace('/', '\\'))) && !TimecycleSwapReset.IsShared(text))
			{
				if (ownedBy.TryGetValue(text, out string value))
				{
					list2.Add((item, value));
				}
				else if (!overRedux || hasBaseStock(text))
				{
					list.Add(item);
				}
			}
		}
		return new Plan(list, list2);
	}

	private static string Norm(string p)
	{
		return (p ?? "").Replace('\\', '/').TrimStart('/');
	}
}
