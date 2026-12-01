using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.SvoyRedux;

public static class SvoyRecipeOverSky
{
	public sealed record Rule(string SettingId, Regex Re);

	public sealed class Result
	{
		public byte[]? Bytes { get; set; }

		public List<string> Changed { get; } = new List<string>();

		public List<string> Settings { get; } = new List<string>();

		public List<string> Absent { get; } = new List<string>();
	}

	public const string VisualSettingsPath = "common/data/visualsettings.dat";

	private const string AtomSource = "update/update.rpf:common/data/visualsettings.dat";

	private static readonly TimeSpan RegexBudget = TimeSpan.FromMilliseconds(250.0);

	private static readonly Regex LineRx = new Regex("^(?<lead>[ \\t]*)(?<key>[A-Za-z_][\\w.\\[\\]]*)(?<sep>[ \\t]+)(?<val>[^\\s#](?:[^#]*[^\\s#])?)(?<tail>[ \\t]*(?:#.*)?)$", RegexOptions.CultureInvariant);

	public static bool IsVisualSettings(string? path)
	{
		return string.Equals((path ?? "").Replace('\\', '/').TrimStart('/'), "common/data/visualsettings.dat", StringComparison.OrdinalIgnoreCase);
	}

	public static List<Rule> Rules(JsonElement recipe, JsonElement index, IReadOnlyCollection<string>? skipped = null)
	{
		List<Rule> list = new List<Rule>();
		if (recipe.ValueKind != JsonValueKind.Object || index.ValueKind != JsonValueKind.Object)
		{
			return list;
		}
		if (!recipe.TryGetProperty("settings", out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return list;
		}
		if (!index.TryGetProperty("settings", out var value2) || value2.ValueKind != JsonValueKind.Object)
		{
			return list;
		}
		HashSet<string> hashSet = FileOwners(index);
		HashSet<string> hashSet2 = new HashSet<string>(skipped ?? Array.Empty<string>(), StringComparer.Ordinal);
		foreach (JsonProperty item in value.EnumerateObject())
		{
			if (hashSet2.Contains(item.Name) || !value2.TryGetProperty(item.Name, out var value3) || value3.ValueKind != JsonValueKind.Object || Str(value3, "layer") == "part" || (hashSet != null && !hashSet.Contains(item.Name)) || !EditsFile(item.Value, value3) || !value3.TryGetProperty("match", out var value4) || value4.ValueKind != JsonValueKind.Array)
			{
				continue;
			}
			foreach (JsonElement item2 in value4.EnumerateArray())
			{
				if (item2.ValueKind != JsonValueKind.Object)
				{
					continue;
				}
				string text = Str(item2, "re");
				if (text != null && text.Length > 0 && (!item2.TryGetProperty("when", out var value5) || value5.ValueKind != JsonValueKind.Array || value5.EnumerateArray().Any((JsonElement w) => w.ValueKind == JsonValueKind.String && w.GetString() == "changed")))
				{
					Regex re;
					try
					{
						re = new Regex(text, RegexOptions.CultureInvariant, RegexBudget);
					}
					catch (ArgumentException)
					{
						continue;
					}
					list.Add(new Rule(item.Name, re));
				}
			}
		}
		return list;
	}

	public static Result Carry(byte[] sky, byte[] live, IReadOnlyList<Rule> rules)
	{
		Result result = new Result();
		if (rules.Count == 0)
		{
			return result;
		}
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (var item3 in Lines(Encoding.Latin1.GetString(live)))
		{
			string item = item3.Key;
			string item2 = item3.Val;
			string atom = ("update/update.rpf:common/data/visualsettings.dat|" + item).ToLowerInvariant();
			Rule rule = rules.FirstOrDefault((Rule r) => SafeMatch(r.Re, atom));
			if ((object)rule != null)
			{
				dictionary[item] = item2;
				dictionary2.TryAdd(item, rule.SettingId);
			}
		}
		if (dictionary.Count == 0)
		{
			return result;
		}
		foreach (Rule rule2 in rules)
		{
			if (dictionary2.ContainsValue(rule2.SettingId) && !result.Settings.Contains(rule2.SettingId))
			{
				result.Settings.Add(rule2.SettingId);
			}
		}
		string[] array = Encoding.Latin1.GetString(sky).Split('\n');
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		for (int num = 0; num < array.Length; num++)
		{
			string text = array[num];
			bool flag = text.EndsWith('\r');
			string text2;
			if (!flag)
			{
				text2 = text;
			}
			else
			{
				string text3 = text;
				text2 = text3.Substring(0, text3.Length - 1);
			}
			string input = text2;
			Match match = LineRx.Match(input);
			if (!match.Success)
			{
				continue;
			}
			string value = match.Groups["key"].Value;
			if (!dictionary.TryGetValue(value, out var value2))
			{
				continue;
			}
			hashSet.Add(value);
			if (!SameValue(match.Groups["val"].Value, value2))
			{
				array[num] = match.Groups["lead"].Value + value + match.Groups["sep"].Value + value2 + match.Groups["tail"].Value + (flag ? "\r" : "");
				if (!result.Changed.Contains(value, StringComparer.OrdinalIgnoreCase))
				{
					result.Changed.Add(value);
				}
			}
		}
		foreach (string key in dictionary.Keys)
		{
			if (!hashSet.Contains(key))
			{
				result.Absent.Add(key);
			}
		}
		if (result.Changed.Count > 0)
		{
			result.Bytes = Encoding.Latin1.GetBytes(string.Join("\n", array));
		}
		return result;
	}

	public static Result? Apply(List<KeyValuePair<string, byte[]>> replacements, Func<string, byte[]?> liveFile, IReadOnlyList<Rule> rules)
	{
		if (rules.Count == 0)
		{
			return null;
		}
		int num = replacements.FindIndex((KeyValuePair<string, byte[]> r) => IsVisualSettings(r.Key));
		if (num < 0)
		{
			return null;
		}
		byte[] array = liveFile("common/data/visualsettings.dat");
		if (array == null)
		{
			return null;
		}
		Result result = Carry(replacements[num].Value, array, rules);
		if (result.Bytes != null)
		{
			replacements[num] = new KeyValuePair<string, byte[]>(replacements[num].Key, result.Bytes);
		}
		return result;
	}

	private static IEnumerable<(string Key, string Val)> Lines(string text)
	{
		string[] array = text.Split('\n');
		foreach (string text2 in array)
		{
			Match match = LineRx.Match(text2.TrimEnd('\r'));
			if (match.Success)
			{
				yield return (Key: match.Groups["key"].Value, Val: match.Groups["val"].Value);
			}
		}
	}

	private static bool SameValue(string a, string b)
	{
		if (string.Equals(a, b, StringComparison.Ordinal))
		{
			return true;
		}
		if (double.TryParse(a.TrimEnd('f', 'F'), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && double.TryParse(b.TrimEnd('f', 'F'), NumberStyles.Float, CultureInfo.InvariantCulture, out var result2))
		{
			return result == result2;
		}
		return false;
	}

	private static bool SafeMatch(Regex rx, string s)
	{
		try
		{
			return rx.IsMatch(s);
		}
		catch (RegexMatchTimeoutException)
		{
			return false;
		}
	}

	private static bool EditsFile(JsonElement v, JsonElement def)
	{
		switch (v.ValueKind)
		{
		case JsonValueKind.True:
		{
			string text = Str(def, "like_default");
			return text != null && text.Length > 0;
		}
		case JsonValueKind.String:
		{
			JsonElement value3;
			JsonElement value4;
			return def.TryGetProperty("choice", out value3) && value3.ValueKind == JsonValueKind.Object && value3.TryGetProperty(v.GetString(), out value4) && value4.ValueKind == JsonValueKind.String;
		}
		case JsonValueKind.Object:
		{
			JsonElement value;
			JsonElement value2;
			return (v.TryGetProperty("like", out value) && value.ValueKind == JsonValueKind.String) || (v.TryGetProperty("custom", out value2) && value2.ValueKind == JsonValueKind.Number);
		}
		default:
			return false;
		}
	}

	private static HashSet<string>? FileOwners(JsonElement index)
	{
		if (!index.TryGetProperty("files", out var value) || value.ValueKind != JsonValueKind.Object || !value.EnumerateObject().Any())
		{
			return null;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (JsonProperty item in value.EnumerateObject())
		{
			if (item.Value.ValueKind != JsonValueKind.Array)
			{
				continue;
			}
			foreach (JsonElement item2 in item.Value.EnumerateArray())
			{
				if (item2.ValueKind != JsonValueKind.Object || !IsVisualSettings(Str(item2, "target")) || !item2.TryGetProperty("owners", out var value2) || value2.ValueKind != JsonValueKind.Object)
				{
					continue;
				}
				foreach (JsonProperty item3 in value2.EnumerateObject())
				{
					hashSet.Add(item3.Name);
				}
			}
		}
		return hashSet;
	}

	private static string? Str(JsonElement o, string name)
	{
		if (!o.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}
}
