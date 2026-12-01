using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Sky;

public static class TimecycleProBase
{
	public const string VisualSettingsPath = "common/data/visualsettings.dat";

	public static readonly IReadOnlyList<string> ParticleFiles = new string[26]
	{
		"blizzard_render_drop", "blizzard_render_ground", "blizzard_render_mist", "countryside_render_ground", "desert_render_ground", "desert_render_ground_heavy", "firefly_render_drop", "fly_render_drop", "fog_render_ground", "lake_fog_render_drop",
		"lake_fog_render_ground", "pollen_render_drop", "rainstorm_render_drop", "rainstorm_render_ground", "rainstorm_render_mist", "snowheavy_render_drop", "snowheavy_render_ground", "snowheavy_render_mist", "snowlight_render_drop", "thunder_render_drop",
		"thunder_render_ground", "thunder_render_mist", "underwater_render_drop", "underwater_render_mist", "urban_dust_render_drop", "woodland_mist_render_ground"
	};

	private static readonly Regex RegionTag = new Regex("<region\\s+name\\s*=\\s*\"(?<name>[^\"]*)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex VarLine = new Regex("^\\s*<(?<var>[a-z0-9_]+)>(?<vals>[^<]*)</\\k<var>>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex ModOpen = new Regex("<modifier\\s+name\\s*=\\s*\"(?<name>[^\"]*)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public static IEnumerable<string> Paths(IEnumerable<string> particleFiles)
	{
		foreach (string vanillaWeather in TimecycleEditApplier.VanillaWeathers)
		{
			yield return "common/data/timecycle/" + vanillaWeather + ".xml";
		}
		for (int i = 1; i <= 4; i++)
		{
			yield return $"common/data/timecycle/timecycle_mods_{i}.xml";
		}
		yield return "common/data/visualsettings.dat";
		yield return "common/data/levels/gta5/weather.xml";
		yield return "common/data/watertune.xml";
		yield return "common/data/effects/vfxlightningsettings.xml";
		foreach (string particleFile in particleFiles)
		{
			yield return "common/data/levels/gta5/weather/" + particleFile + ".xml";
		}
	}

	private static double R5(double v)
	{
		double num = Math.Round(v, 5);
		if (num != 0.0)
		{
			return num;
		}
		return 0.0;
	}

	public static Dictionary<string, Dictionary<string, double[]>> ParseWeather(string xml, string file, List<string> issues)
	{
		Dictionary<string, Dictionary<string, double[]>> dictionary = new Dictionary<string, Dictionary<string, double[]>>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, double[]> value = null;
		int num = 0;
		string[] array = xml.Split('\n');
		foreach (string input in array)
		{
			num++;
			Match match = RegionTag.Match(input);
			if (match.Success)
			{
				string key = match.Groups["name"].Value.Trim().ToUpperInvariant();
				if (!dictionary.TryGetValue(key, out value))
				{
					value = (dictionary[key] = new Dictionary<string, double[]>(StringComparer.Ordinal));
				}
				continue;
			}
			Match match2 = VarLine.Match(input);
			if (!match2.Success || value == null)
			{
				continue;
			}
			string value2 = match2.Groups["var"].Value;
			switch (value2)
			{
			case "timecycle_keyframe_data":
			case "cycle":
			case "region":
				continue;
			}
			string[] array2 = match2.Groups["vals"].Value.Replace('>', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
			if (array2.Length != 13)
			{
				issues.Add($"{file}:{num} {value2}: {array2.Length}/13");
				continue;
			}
			double[] array3 = new double[13];
			bool flag = true;
			for (int j = 0; (j < 13) & flag; j++)
			{
				flag = double.TryParse(array2[j], NumberStyles.Float, CultureInfo.InvariantCulture, out array3[j]) && double.IsFinite(array3[j]);
			}
			if (!flag)
			{
				issues.Add($"{file}:{num} {value2}: NaN");
				continue;
			}
			if (value.ContainsKey(value2))
			{
				issues.Add($"{file}:{num} {value2}: x2");
			}
			value[value2] = array3.Select(R5).ToArray();
		}
		return dictionary;
	}

	public static Dictionary<string, double> ParseVisualSettings(string text)
	{
		Dictionary<string, double> dictionary = new Dictionary<string, double>(StringComparer.Ordinal);
		string[] array = text.Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].Trim();
			if (text2.Length != 0 && !text2.StartsWith('#') && !text2.StartsWith("//"))
			{
				string[] array2 = text2.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
				if (array2.Length >= 2 && double.TryParse(array2[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && double.IsFinite(result))
				{
					dictionary[array2[0]] = R5(result);
				}
			}
		}
		return dictionary;
	}

	public static void ParseMods(string text, string file, Dictionary<string, Dictionary<string, double[]>> into, Dictionary<string, string> fileOf, List<string> issues)
	{
		Dictionary<string, double[]> dictionary = null;
		int num = 0;
		string[] array = text.Split('\n');
		foreach (string text2 in array)
		{
			num++;
			Match match = ModOpen.Match(text2);
			if (match.Success)
			{
				string value = match.Groups["name"].Value;
				if (into.ContainsKey(value))
				{
					issues.Add($"{file}:{num} {value}: x2");
				}
				dictionary = (into[value] = new Dictionary<string, double[]>(StringComparer.Ordinal));
				fileOf[value] = file;
				continue;
			}
			if (text2.Contains("</modifier>", StringComparison.OrdinalIgnoreCase))
			{
				dictionary = null;
				continue;
			}
			Match match2 = VarLine.Match(text2);
			if (match2.Success && dictionary != null)
			{
				string[] array2 = match2.Groups["vals"].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
				if (array2.Length != 2 || !double.TryParse(array2[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || !double.TryParse(array2[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var result2))
				{
					issues.Add($"{file}:{num} {match2.Groups["var"].Value}: {array2.Length}/2");
				}
				else
				{
					dictionary[match2.Groups["var"].Value] = new double[2]
					{
						R5(result),
						R5(result2)
					};
				}
			}
		}
	}

	public static string BuildJson(Func<string, byte[]?> read, string source)
	{
		List<string> list = new List<string>();
		SortedDictionary<string, object> sortedDictionary = new SortedDictionary<string, object>(StringComparer.Ordinal);
		foreach (string vanillaWeather in TimecycleEditApplier.VanillaWeathers)
		{
			byte[] array = read("common/data/timecycle/" + vanillaWeather + ".xml");
			if (array != null)
			{
				Dictionary<string, Dictionary<string, double[]>> source2 = ParseWeather(Text(array), vanillaWeather + ".xml", list);
				sortedDictionary[vanillaWeather] = ((IEnumerable<KeyValuePair<string, Dictionary<string, double[]>>>)source2).ToDictionary((Func<KeyValuePair<string, Dictionary<string, double[]>>, string>)((KeyValuePair<string, Dictionary<string, double[]>> kv) => kv.Key), (Func<KeyValuePair<string, Dictionary<string, double[]>>, object>)((KeyValuePair<string, Dictionary<string, double[]>> kv) => new SortedDictionary<string, double[]>(kv.Value, StringComparer.Ordinal)));
			}
		}
		Dictionary<string, Dictionary<string, double[]>> dictionary = new Dictionary<string, Dictionary<string, double[]>>(StringComparer.Ordinal);
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.Ordinal);
		for (int num = 1; num <= 4; num++)
		{
			byte[] array2 = read($"common/data/timecycle/timecycle_mods_{num}.xml");
			if (array2 != null)
			{
				ParseMods(Text(array2), $"timecycle_mods_{num}.xml", dictionary, dictionary2, list);
			}
		}
		byte[] array3 = read("common/data/visualsettings.dat");
		Dictionary<string, double> value = ((array3 == null) ? new Dictionary<string, double>() : ParseVisualSettings(Text(array3)));
		SortedDictionary<string, double> xml = new SortedDictionary<string, double>(StringComparer.Ordinal);
		Flat("common/data/levels/gta5/weather.xml");
		Flat("common/data/watertune.xml");
		Flat("common/data/effects/vfxlightningsettings.xml");
		foreach (string particleFile in ParticleFiles)
		{
			Flat("common/data/levels/gta5/weather/" + particleFile + ".xml");
		}
		return JsonSerializer.Serialize(new Dictionary<string, object>
		{
			["v"] = 1,
			["source"] = source,
			["weathers"] = sortedDictionary,
			["vs"] = value,
			["xml"] = xml,
			["mods"] = dictionary,
			["modFiles"] = dictionary2,
			["issues"] = list.Take(500).ToList()
		});
		void Flat(string rel)
		{
			byte[] array4 = read(rel);
			if (array4 == null)
			{
				return;
			}
			foreach (var (text2, v) in GameXmlEditApplier.Flatten(Text(array4)))
			{
				xml[rel + "|" + text2] = R5(v);
			}
		}
	}

	private static string Text(byte[] b)
	{
		int num = ((b.Length >= 3 && b[0] == 239 && b[1] == 187 && b[2] == 191) ? 3 : 0);
		return Encoding.UTF8.GetString(b, num, b.Length - num);
	}
}
