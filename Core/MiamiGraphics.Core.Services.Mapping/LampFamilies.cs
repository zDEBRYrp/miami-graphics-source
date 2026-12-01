using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Mapping;

public static class LampFamilies
{
	public const string Street = "street";

	public const string Crossing = "crossing";

	public const string Wall = "wall";

	public const string Flood = "flood";

	public static readonly IReadOnlyList<string> All = new string[4] { "street", "crossing", "wall", "flood" };

	private static readonly (string Group, Regex Rx)[] Rules = new (string, Regex)[4]
	{
		("street", new Regex("^(prop_streetlight_[a-z0-9_]+|prop_oldlight_01[a-c])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
		("crossing", new Regex("^prop_traffic_0(1[abd]|2[ab])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
		("wall", new Regex("^(prop_wall_light_[a-z0-9_]+|prop_walllight_ld_01)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)),
		("flood", new Regex("^(prop_ind_light_[a-z0-9]+|prop_construcionlamp_01|prop_dt1_13_(groundlight|walllightsource))$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
	};

	public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Files = new Dictionary<string, IReadOnlyList<string>>
	{
		["street"] = MappingLocations.Lamps.Core.Select((string m) => m + ".yft").Concat(new string[3] { "prop_oldlight_01a.yft", "prop_oldlight_01b.yft", "prop_oldlight_01c.yft" }).ToArray(),
		["crossing"] = new string[5] { "prop_traffic_01a.yft", "prop_traffic_01b.yft", "prop_traffic_01d.yft", "prop_traffic_02a.yft", "prop_traffic_02b.yft" },
		["wall"] = new string[36]
		{
			"prop_wall_light_01a.yft", "prop_wall_light_02a.yft", "prop_wall_light_03a.yft", "prop_wall_light_03b.yft", "prop_wall_light_04a.yft", "prop_wall_light_05a.yft", "prop_wall_light_05c.yft", "prop_wall_light_06a.yft", "prop_wall_light_07a.yft", "prop_wall_light_09a.yft",
			"prop_wall_light_09b.yft", "prop_wall_light_09c.yft", "prop_wall_light_09d.yft", "prop_wall_light_12a.yft", "prop_wall_light_13_snw.yft", "prop_wall_light_13a.yft", "prop_wall_light_14a.yft", "prop_wall_light_14b.yft", "prop_wall_light_15a.yft", "prop_wall_light_16a.yft",
			"prop_wall_light_16b.yft", "prop_wall_light_16c.yft", "prop_wall_light_16d.yft", "prop_wall_light_16e.yft", "prop_wall_light_17a.yft", "prop_wall_light_19a.yft", "prop_wall_light_20a.yft", "prop_walllight_ld_01.yft", "prop_wall_light_08a.ydr", "prop_wall_light_10a.ydr",
			"prop_wall_light_10b.ydr", "prop_wall_light_10c.ydr", "prop_wall_light_11.ydr", "prop_wall_light_12.ydr", "prop_wall_light_17b.ydr", "prop_wall_light_18a.ydr"
		},
		["flood"] = new string[14]
		{
			"prop_ind_light_02a.yft", "prop_ind_light_02b.yft", "prop_ind_light_02c.yft", "prop_ind_light_03a.yft", "prop_ind_light_03b.yft", "prop_ind_light_03c.yft", "prop_ind_light_04.yft", "prop_ind_light_05.yft", "prop_ind_light_01a.ydr", "prop_ind_light_01b.ydr",
			"prop_ind_light_01c.ydr", "prop_construcionlamp_01.ydr", "prop_dt1_13_groundlight.ydr", "prop_dt1_13_walllightsource.ydr"
		}
	};

	public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Flicker = new Dictionary<string, IReadOnlyList<string>>
	{
		["few"] = new string[5] { "prop_streetlight_03d", "prop_streetlight_05_b", "prop_streetlight_07b", "prop_streetlight_10", "prop_streetlight_12b" },
		["many"] = new string[10] { "prop_streetlight_03d", "prop_streetlight_05_b", "prop_streetlight_07b", "prop_streetlight_10", "prop_streetlight_12b", "prop_streetlight_04", "prop_streetlight_08", "prop_streetlight_11c", "prop_streetlight_14a", "prop_streetlight_06" }
	};

	public static string? GroupOf(string model)
	{
		string input = StripExt(model);
		(string, Regex)[] rules = Rules;
		for (int i = 0; i < rules.Length; i++)
		{
			(string, Regex) tuple = rules[i];
			var (result, _) = tuple;
			if (tuple.Item2.IsMatch(input))
			{
				return result;
			}
		}
		return null;
	}

	private static string StripExt(string model)
	{
		string text = (model ?? "").Trim().ToLowerInvariant();
		string[] array = new string[2] { ".yft", ".ydr" };
		foreach (string text2 in array)
		{
			if (text.EndsWith(text2, StringComparison.Ordinal))
			{
				string text3 = text;
				int length = text2.Length;
				return text3.Substring(0, text3.Length - length);
			}
		}
		return text;
	}

	public static IEnumerable<string> FilesOf(IEnumerable<string>? groups)
	{
		if (groups != null)
		{
			return groups.Where(Files.ContainsKey).Distinct(StringComparer.OrdinalIgnoreCase).SelectMany((string g) => Files[g]);
		}
		return MappingLocations.Lamps.Core.Select((string m) => m + ".yft");
	}
}
