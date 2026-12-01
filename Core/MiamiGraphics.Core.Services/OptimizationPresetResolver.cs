using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MiamiGraphics.Core.Services;

public static class OptimizationPresetResolver
{
	public sealed record Resolution(IReadOnlyDictionary<string, int?> Selections, IReadOnlyList<string> UnmappedKeys, IReadOnlyList<string> CustomGroups);

	private const double Eps = 1E-06;

	public static Resolution Resolve(string presetXml, OptimizationCatalog catalog)
	{
		return Resolve(GtaSettingsModel.FromXml(presetXml), catalog);
	}

	public static Resolution Resolve(GtaSettingsModel preset, OptimizationCatalog catalog)
	{
		Dictionary<string, int?> dictionary = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		HashSet<string> explained = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (OptimizationGroup item in catalog.Groups.Where((OptimizationGroup g) => g.TouchesSettings))
		{
			foreach (string item2 in catalog.KeysOwnedBy(item.Key))
			{
				explained.Add(item2);
			}
			int? value = BestMatch(item, preset);
			dictionary[item.Key] = value;
			if (!value.HasValue)
			{
				list.Add(item.Key);
			}
		}
		GtaSettingsModel defaults = GtaSettingsModel.Defaults();
		string[] unmappedKeys = (from k in GtaSettingsKeyMap.KnownKeys
			where !explained.Contains(k)
			where !string.Equals(GtaSettingsKeyMap.Read(preset, k), GtaSettingsKeyMap.Read(defaults, k), StringComparison.Ordinal)
			select k).OrderBy((string k) => k, StringComparer.OrdinalIgnoreCase).ToArray();
		return new Resolution(dictionary, unmappedKeys, list);
	}

	private static int? BestMatch(OptimizationGroup group, GtaSettingsModel preset)
	{
		foreach (OptimizationOption item in Meaningful(group))
		{
			bool flag = true;
			foreach (var (key, b) in item.Settings)
			{
				string text3 = GtaSettingsKeyMap.Read(preset, key);
				if (text3 == null || !SameValue(text3, b))
				{
					flag = false;
					break;
				}
			}
			if (flag)
			{
				return item.Idx;
			}
		}
		return ClampMatch(group, preset);
	}

	private static IEnumerable<OptimizationOption> Meaningful(OptimizationGroup group)
	{
		return group.Options.Where((OptimizationOption o) => o.Settings.Count > 0);
	}

	private static int? ClampMatch(OptimizationGroup group, GtaSettingsModel preset)
	{
		List<OptimizationOption> list = Meaningful(group).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		Dictionary<string, (double, double)> dictionary = ScaleBounds(list);
		foreach (OptimizationOption item in list)
		{
			bool flag = true;
			foreach (var (key, text3) in item.Settings)
			{
				string text4 = GtaSettingsKeyMap.Read(preset, key);
				if (text4 == null)
				{
					flag = false;
					break;
				}
				if (!SameValue(text4, text3))
				{
					if (!dictionary.TryGetValue(key, out var value) || !TryNumber(text4, out var value2) || !TryNumber(text3, out var value3))
					{
						flag = false;
						break;
					}
					bool num = value2 < value.Item1 - 1E-06 && Math.Abs(value3 - value.Item1) < 1E-06;
					bool flag2 = value2 > value.Item2 + 1E-06 && Math.Abs(value3 - value.Item2) < 1E-06;
					if (!num && !flag2)
					{
						flag = false;
						break;
					}
				}
			}
			if (flag)
			{
				return item.Idx;
			}
		}
		return null;
	}

	private static Dictionary<string, (double Min, double Max)> ScaleBounds(IReadOnlyList<OptimizationOption> options)
	{
		Dictionary<string, (double, double)> dictionary = new Dictionary<string, (double, double)>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (OptimizationOption option in options)
		{
			foreach (var (text3, raw) in option.Settings)
			{
				if (!TryNumber(raw, out var value))
				{
					hashSet.Add(text3);
				}
				else
				{
					dictionary[text3] = (dictionary.TryGetValue(text3, out var value2) ? (Math.Min(value2.Item1, value), Math.Max(value2.Item2, value)) : (value, value));
				}
			}
		}
		foreach (string item in hashSet)
		{
			dictionary.Remove(item);
		}
		return dictionary;
	}

	private static bool TryNumber(string raw, out double value)
	{
		if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
		{
			return true;
		}
		if (bool.TryParse(raw, out var result))
		{
			value = (result ? 1 : 0);
			return true;
		}
		value = 0.0;
		return false;
	}

	private static bool SameValue(string a, string b)
	{
		if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var result2))
		{
			return Math.Abs(result - result2) < 1E-06;
		}
		bool? flag = AsBool(a);
		bool? flag2 = AsBool(b);
		if (flag.HasValue && flag2.HasValue)
		{
			return flag == flag2;
		}
		return false;
		static bool? AsBool(string s)
		{
			if (!bool.TryParse(s, out var result3))
			{
				if (!int.TryParse(s, out var result4))
				{
					return null;
				}
				return result4 != 0;
			}
			return result3;
		}
	}
}
