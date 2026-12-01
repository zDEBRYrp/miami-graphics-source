using System;
using System.Collections.Generic;
using System.Linq;
using MiamiGraphics.Core.Services.Clothing;

namespace MiamiGraphics.Core.Services.Arena;

public static class ArenaAssetRejects
{
	public static bool IsModelFile(string f)
	{
		if (!f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
		{
			return f.EndsWith(".yft", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static IReadOnlyList<string> Find(IEnumerable<string> ours, DateTime installedAtUtc, IReadOnlyList<MajesticAssetRejects.Session> sessions, IEnumerable<string>? known = null)
	{
		HashSet<string> hashSet = new HashSet<string>(ours.Where(IsModelFile), StringComparer.OrdinalIgnoreCase);
		if (hashSet.Count == 0)
		{
			return Array.Empty<string>();
		}
		HashSet<string> hashSet2 = new HashSet<string>(known ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		foreach (MajesticAssetRejects.Session item in sessions.Where((MajesticAssetRejects.Session s) => s.StartedUtc >= installedAtUtc))
		{
			foreach (string item2 in item.Rejected)
			{
				if (!item2.Contains('/') && hashSet.Contains(item2) && !hashSet2.Contains(item2) && !list.Contains(item2, StringComparer.OrdinalIgnoreCase))
				{
					list.Add(item2);
				}
			}
		}
		return list;
	}

	public static IEnumerable<string> ObjectFiles(ArenaRecipe r)
	{
		return (r.Objects ?? new List<ArenaObjectEdit>()).Where((ArenaObjectEdit o) => !string.IsNullOrWhiteSpace(o.Name)).SelectMany((ArenaObjectEdit o) => new string[2]
		{
			o.Name + ".ydr",
			o.Name + ".yft"
		});
	}
}
