using System;
using System.Collections.Generic;
using System.Linq;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public sealed record OptimizationCatalog(IReadOnlyList<OptimizationGroup> Groups, IReadOnlyDictionary<string, string> KeyOwners, IReadOnlyDictionary<string, string>? FileKeyOwners = null)
{
	public static readonly IReadOnlySet<string> RetiredGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "garbage", "interiors" };

	public static string FileKey(string targetPath, string key)
	{
		return targetPath + "|" + key;
	}

	public OptimizationCatalog WithoutRetired()
	{
		if (!Groups.Any((OptimizationGroup g) => RetiredGroups.Contains(g.Key)))
		{
			return this;
		}
		return new OptimizationCatalog(Groups.Where((OptimizationGroup g) => !RetiredGroups.Contains(g.Key)).ToList(), Keep(KeyOwners), (FileKeyOwners == null) ? null : Keep(FileKeyOwners));
		static Dictionary<string, string> Keep(IReadOnlyDictionary<string, string> owners)
		{
			return owners.Where((KeyValuePair<string, string> p) => !RetiredGroups.Contains(p.Value)).ToDictionary((KeyValuePair<string, string> p) => p.Key, (KeyValuePair<string, string> p) => p.Value, StringComparer.OrdinalIgnoreCase);
		}
	}

	public OptimizationGroup? Find(string groupKey)
	{
		return Groups.FirstOrDefault((OptimizationGroup g) => string.Equals(g.Key, groupKey, StringComparison.OrdinalIgnoreCase));
	}

	public IReadOnlyList<string> KeysOwnedBy(string groupKey)
	{
		return (from p in KeyOwners
			where string.Equals(p.Value, groupKey, StringComparison.OrdinalIgnoreCase)
			select p.Key).OrderBy((string k) => k, StringComparer.OrdinalIgnoreCase).ToArray();
	}

	public IReadOnlyList<string> Validate()
	{
		List<string> list = new List<string>();
		foreach (var (text3, text4) in KeyOwners)
		{
			if (!GtaSettingsKeyMap.IsKnown(text3))
			{
				list.Add(Loc.T("error.optCatalog.keyUnknownToLauncher", ("key", text3), ("group", text4)));
			}
			if ((object)Find(text4) == null)
			{
				list.Add(Loc.T("error.optCatalog.keyOwnerMissing", ("key", text3), ("group", text4)));
			}
		}
		foreach (OptimizationGroup g in Groups)
		{
			if (g.Options.Count == 0)
			{
				list.Add(Loc.T("error.optCatalog.groupNoOptions", ("group", g.Key)));
				continue;
			}
			if (g.Options.All((OptimizationOption o) => o.Idx != g.ResetIndex))
			{
				list.Add(Loc.T("error.optCatalog.resetIndexMissing", ("group", g.Key), ("index", g.ResetIndex)));
			}
			foreach (OptimizationOption option in g.Options)
			{
				foreach (string key in option.Settings.Keys)
				{
					if (!KeyOwners.TryGetValue(key, out string value))
					{
						list.Add(Loc.T("error.optCatalog.writesUnregisteredKey", ("group", g.Key), ("key", key)));
					}
					else if (!string.Equals(value, g.Key, StringComparison.OrdinalIgnoreCase))
					{
						list.Add(Loc.T("error.optCatalog.writesForeignKey", ("group", g.Key), ("key", key), ("owner", value)));
					}
				}
			}
			IReadOnlyDictionary<string, string> fileKeyOwners = FileKeyOwners;
			foreach (OptimizationOption option2 in g.Options)
			{
				foreach (OptimizationFileEdit fileEdit in option2.FileEdits)
				{
					string text5 = FileKey(fileEdit.TargetPath, fileEdit.Key);
					if (fileKeyOwners == null || !fileKeyOwners.TryGetValue(text5, out var value2))
					{
						list.Add(Loc.T("error.optCatalog.editsUnregisteredKey", ("group", g.Key), ("key", text5)));
					}
					else if (!string.Equals(value2, g.Key, StringComparison.OrdinalIgnoreCase))
					{
						list.Add(Loc.T("error.optCatalog.editsForeignKey", ("group", g.Key), ("key", text5), ("owner", value2)));
					}
				}
			}
		}
		return list;
	}
}
