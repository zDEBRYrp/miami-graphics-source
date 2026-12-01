using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxMuzzleMetas
{
	public sealed class Entry
	{
		public string Weapon = "";

		public bool Suppressor;

		public Dictionary<string, Match> Tokens { get; } = new Dictionary<string, Match>(StringComparer.Ordinal);

		public string? Text(string field)
		{
			if (!Tokens.TryGetValue(field, out Match value))
			{
				return null;
			}
			if (!value.Groups[1].Success)
			{
				return "";
			}
			return value.Groups[1].Value.Trim();
		}

		public double? Value(string field)
		{
			if (Tokens.TryGetValue(field, out Match value))
			{
				Match match = ValueAttr.Match(value.Value);
				if (match != null && match.Success)
				{
					return FxWeaponMetas.ParseNum(match.Groups[1].Value);
				}
			}
			return null;
		}

		public bool? Bool(string field)
		{
			if (Tokens.TryGetValue(field, out Match value))
			{
				Match match = ValueAttr.Match(value.Value);
				if (match != null && match.Success)
				{
					return match.Groups[1].Value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
				}
			}
			return null;
		}

		public double[]? Vec(string field)
		{
			if (!Tokens.TryGetValue(field, out Match value))
			{
				return null;
			}
			double[] array = new double[3];
			foreach (Match item in XyzAttr.Matches(value.Value))
			{
				int num = item.Groups[1].Value[0] - 120;
				if (num >= 0 && num < 3)
				{
					array[num] = FxWeaponMetas.ParseNum(item.Groups[2].Value).GetValueOrDefault();
				}
			}
			return array;
		}

		public string? Token(string field)
		{
			if (!Tokens.TryGetValue(field, out Match value))
			{
				return null;
			}
			return value.Value;
		}
	}

	public const string FlashFx = "FlashFx";

	public const string FlashFxAlt = "FlashFxAlt";

	public const string FlashFxFP = "FlashFxFP";

	public const string FlashFxFPAlt = "FlashFxFPAlt";

	public const string MuzzleSmokeFx = "MuzzleSmokeFx";

	public const string MuzzleSmokeFxFP = "MuzzleSmokeFxFP";

	public const string ShellFx = "ShellFx";

	public const string ShellFxFP = "ShellFxFP";

	public const string FlashFxScale = "FlashFxScale";

	public const string IncPerShot = "MuzzleSmokeFxIncPerShot";

	public const string LightEnabled = "FlashFxLightEnabled";

	public const string LightMin = "FlashFxLightRGBAMin";

	public const string LightMax = "FlashFxLightRGBAMax";

	public const string LightIntensity = "FlashFxLightIntensityMinMax";

	public const string LightRange = "FlashFxLightRangeMinMax";

	public static readonly IReadOnlyList<string> TextFields = new string[8] { "FlashFx", "FlashFxAlt", "FlashFxFP", "FlashFxFPAlt", "MuzzleSmokeFx", "MuzzleSmokeFxFP", "ShellFx", "ShellFxFP" };

	public static readonly IReadOnlyList<string> ValueFields = new string[3] { "FlashFxScale", "MuzzleSmokeFxIncPerShot", "FlashFxLightEnabled" };

	public static readonly IReadOnlyList<string> VecFields = new string[4] { "FlashFxLightRGBAMin", "FlashFxLightRGBAMax", "FlashFxLightIntensityMinMax", "FlashFxLightRangeMinMax" };

	public static readonly IReadOnlyList<string> AllFields = TextFields.Concat(ValueFields).Concat(VecFields).ToArray();

	public const string SuppressorType = "CWeaponComponentSuppressorInfo";

	private static readonly Regex ItemRx = new Regex("<Item\\s+type\\s*=\\s*\"(CWeaponInfo|CWeaponComponentSuppressorInfo)\"\\s*>", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex AnyItemRx = new Regex("<Item\\s+type\\s*=\\s*\"", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex NameRx = new Regex("<Name>\\s*([^<]+?)\\s*</Name>", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex ValueAttr = new Regex("value\\s*=\\s*\"([^\"]*)\"", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex XyzAttr = new Regex("\\b([xyzw])\\s*=\\s*\"([^\"]*)\"", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Dictionary<string, Regex> FieldRx = AllFields.ToDictionary((string f) => f, (string f) => (!TextFields.Contains(f)) ? ((!ValueFields.Contains(f)) ? new Regex("<" + f + "(?:\\s+[a-z]\\s*=\\s*\"[^\"]*\")+\\s*/>", RegexOptions.Compiled | RegexOptions.CultureInvariant) : new Regex("<" + f + "\\s+value\\s*=\\s*\"[^\"]*\"\\s*/>", RegexOptions.Compiled | RegexOptions.CultureInvariant)) : new Regex($"<{f}\\s*/>|<{f}>([^<]*)</{f}>", RegexOptions.Compiled | RegexOptions.CultureInvariant), StringComparer.Ordinal);

	public static List<Entry> Parse(string text)
	{
		List<Entry> list = new List<Entry>();
		MatchCollection matchCollection = ItemRx.Matches(text);
		for (int i = 0; i < matchCollection.Count; i++)
		{
			int num = matchCollection[i].Index + matchCollection[i].Length;
			int num2 = ((i + 1 < matchCollection.Count) ? matchCollection[i + 1].Index : text.Length);
			bool flag = matchCollection[i].Groups[1].Value == "CWeaponComponentSuppressorInfo";
			if (flag)
			{
				Match match = AnyItemRx.Match(text, num, num2 - num);
				if (match != null && match.Success)
				{
					num2 = match.Index;
				}
			}
			Match match2 = NameRx.Match(text, num, num2 - num);
			if (!match2.Success)
			{
				continue;
			}
			Entry entry = new Entry
			{
				Weapon = match2.Groups[1].Value.Trim().ToUpperInvariant(),
				Suppressor = flag
			};
			foreach (var (text3, regex2) in FieldRx)
			{
				if (!flag || !(text3 != "FlashFx"))
				{
					Match match3 = regex2.Match(text, num, num2 - num);
					if (match3.Success)
					{
						entry.Tokens[text3] = match3;
					}
				}
			}
			list.Add(entry);
		}
		return list;
	}

	public static string TextToken(string field, string value)
	{
		if (value.Length != 0)
		{
			return $"<{field}>{value}</{field}>";
		}
		return "<" + field + " />";
	}

	public static string F6(double v)
	{
		return v.ToString("0.000000", CultureInfo.InvariantCulture);
	}

	public static string ValueToken(string token, string value)
	{
		return ValueAttr.Replace(token, (Match m) => m.Value.Substring(0, m.Groups[1].Index - m.Index) + value + "\"", 1);
	}

	public static string VecToken(string token, double[] v)
	{
		return XyzAttr.Replace(token, (Match m) =>
		{
			int num = m.Groups[1].Value[0] - 120;
			return (num < 0 || num >= v.Length) ? m.Value : (m.Value.Substring(0, m.Groups[2].Index - m.Index) + F6(v[num]) + "\"");
		});
	}

	public static string Edit(string text, IReadOnlyDictionary<string, Dictionary<string, string>> wants, out int changed)
	{
		changed = 0;
		if (wants.Count == 0)
		{
			return text;
		}
		List<(int, int, string)> list = new List<(int, int, string)>();
		foreach (Entry item in Parse(text))
		{
			if (!wants.TryGetValue(item.Weapon, out Dictionary<string, string> value))
			{
				continue;
			}
			foreach (var (key, text4) in value)
			{
				if (item.Tokens.TryGetValue(key, out Match value2) && !(value2.Value == text4))
				{
					list.Add((value2.Index, value2.Length, text4));
					changed++;
				}
			}
		}
		if (list.Count == 0)
		{
			return text;
		}
		StringBuilder stringBuilder = new StringBuilder(text);
		foreach (var (num, length, value3) in list.OrderByDescending(((int At, int Len, string With) r) => r.At))
		{
			stringBuilder.Remove(num, length);
			stringBuilder.Insert(num, value3);
		}
		return stringBuilder.ToString();
	}

	public static Dictionary<string, Dictionary<string, string>> Tokens(string text)
	{
		Dictionary<string, Dictionary<string, string>> dictionary = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
		foreach (Entry item in Parse(text))
		{
			dictionary[item.Weapon] = item.Tokens.ToDictionary((KeyValuePair<string, Match> kv) => kv.Key, (KeyValuePair<string, Match> kv) => kv.Value.Value, StringComparer.Ordinal);
		}
		return dictionary;
	}

	public static byte[]? CarryOurs(byte[] liveBytes, byte[] newBytes, out int changed)
	{
		byte[] array = FxWeaponMetas.CarryTracers(liveBytes, newBytes, out changed);
		List<FxMuzzleJournalEntry> list;
		try
		{
			list = FxState.ReadInstalled()?.MuzzleJournal ?? new List<FxMuzzleJournalEntry>();
		}
		catch
		{
			list = new List<FxMuzzleJournalEntry>();
		}
		if (list.Count == 0)
		{
			return array;
		}
		byte[] array2 = CarryMuzzle(liveBytes, array ?? newBytes, list, out var changed2);
		changed += changed2;
		if (array2 == null)
		{
			array2 = array;
		}
		return array2;
	}

	public static byte[]? CarryMuzzle(byte[] liveBytes, byte[] newBytes, IEnumerable<FxMuzzleJournalEntry> journal, out int changed)
	{
		changed = 0;
		Dictionary<string, Dictionary<string, string>> dictionary = Tokens(FxWeaponMetas.Decode(liveBytes));
		Dictionary<string, Dictionary<string, string>> dictionary2 = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
		foreach (FxMuzzleJournalEntry item in journal)
		{
			if (dictionary.TryGetValue(item.Weapon, out var value) && value.TryGetValue(item.Field, out var value2) && value2 == item.Wrote)
			{
				if (!dictionary2.TryGetValue(item.Weapon, out var value3))
				{
					value3 = (dictionary2[item.Weapon] = new Dictionary<string, string>(StringComparer.Ordinal));
				}
				value3[item.Field] = item.Wrote;
			}
		}
		if (dictionary2.Count == 0)
		{
			return null;
		}
		string s = Edit(FxWeaponMetas.Decode(newBytes), dictionary2, out changed);
		if (changed != 0)
		{
			return FxWeaponMetas.Encode(s);
		}
		return null;
	}
}
