using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

namespace MiamiGraphics.Core.Services;

public static class BakedMagazines
{
	private sealed class PackRow
	{
		public string? pack { get; set; }

		public Dictionary<string, string[]>? guns { get; set; }
	}

	public const string StubSourceName = "w_sr_mr_mk2_barrel_1.ydr";

	private static readonly Lazy<Dictionary<string, Dictionary<string, string[]>>> Table = new Lazy<Dictionary<string, Dictionary<string, string[]>>>(Load);

	private static readonly Dictionary<string, string[]> Shared = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
	{
		["w_ar_specialcarbine_mag1"] = new string[2] { "w_ar_specialcarbine", "w_ar_heavyrifleh" },
		["w_ar_specialcarbine_mag2"] = new string[2] { "w_ar_specialcarbine", "w_ar_heavyrifleh" },
		["w_ar_carbinerifle_mag1"] = new string[2] { "w_ar_carbinerifle", "w_ar_carbinerifle_reh" },
		["w_ar_carbinerifle_mag2"] = new string[2] { "w_ar_carbinerifle", "w_ar_carbinerifle_reh" },
		["w_ar_assaultrifle_boxmag"] = new string[2] { "w_ar_assaultrifle", "w_ar_assaultrifle_smg" },
		["w_pi_sns_pistol_mag2"] = new string[2] { "w_pi_sns_pistol", "w_pi_ceramic_pistol" }
	};

	private static Dictionary<string, Dictionary<string, string[]>> Load()
	{
		Assembly assembly = typeof(BakedMagazines).Assembly;
		string name = assembly.GetManifestResourceNames().First((string n) => n.EndsWith("baked_magazines.json", StringComparison.OrdinalIgnoreCase));
		using Stream utf8Json = assembly.GetManifestResourceStream(name);
		Dictionary<string, PackRow>? obj = JsonSerializer.Deserialize<Dictionary<string, PackRow>>(utf8Json) ?? new Dictionary<string, PackRow>();
		Dictionary<string, Dictionary<string, string[]>> dictionary = new Dictionary<string, Dictionary<string, string[]>>(StringComparer.OrdinalIgnoreCase);
		foreach (var (key, packRow2) in obj)
		{
			dictionary[key] = new Dictionary<string, string[]>(packRow2.guns ?? new Dictionary<string, string[]>(), StringComparer.OrdinalIgnoreCase);
		}
		return dictionary;
	}

	public static IReadOnlyList<string>? SharedUsers(string model)
	{
		if (!Shared.TryGetValue(model ?? "", out string[] value))
		{
			return null;
		}
		return value;
	}

	public static IEnumerable<(string PackId, string Gun, string Model)> Entries()
	{
		return Table.Value.SelectMany((KeyValuePair<string, Dictionary<string, string[]>> p) => p.Value.SelectMany((KeyValuePair<string, string[]> g) => g.Value.Select((string m) => (p.Key, g.Key, m: m))));
	}

	public static IReadOnlyList<string> StubFileNames(IEnumerable<(string PackId, string InternalName)> guns, Func<string, bool> present)
	{
		Dictionary<string, string[]> listed = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
		foreach (var (text, text2) in guns)
		{
			if (!string.IsNullOrWhiteSpace(text) && !string.IsNullOrWhiteSpace(text2) && Table.Value.TryGetValue(text, out Dictionary<string, string[]> value) && value.TryGetValue(text2, out var value2))
			{
				listed[text2] = value2;
			}
		}
		List<string> list = new List<string>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string[] value5 in listed.Values)
		{
			foreach (string m in value5)
			{
				if (!Shared.TryGetValue(m, out string[] value3) || value3.All((string u) => listed.TryGetValue(u, out string[] value4) && value4.Contains(m, StringComparer.OrdinalIgnoreCase)))
				{
					string text3 = m.ToLowerInvariant() + ".ydr";
					if (!present(text3) && hashSet.Add(text3))
					{
						list.Add(text3);
					}
				}
			}
		}
		return list;
	}
}
