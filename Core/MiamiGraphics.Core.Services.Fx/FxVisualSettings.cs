using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxVisualSettings
{
	public sealed class Result
	{
		public string Text = "";

		public List<FxVsJournalEntry> Journal = new List<FxVsJournalEntry>();

		public int Keys;

		public List<string> Missing = new List<string>();
	}

	public const string Path = "common/data/visualsettings.dat";

	public const string KillDuration = "misc.PedKillOverlay.duration";

	private const string Dmg = "misc.DamageOverlay.";

	public static readonly Dictionary<string, double> Vanilla = new Dictionary<string, double>(StringComparer.Ordinal)
	{
		["RampUpDuration"] = 75.0,
		["HoldDuration"] = 400.0,
		["RampDownDuration"] = 200.0,
		["ColorBottom.red"] = 0.8,
		["ColorBottom.green"] = 0.15,
		["ColorBottom.blue"] = 0.15,
		["ColorTop.red"] = 0.6,
		["ColorTop.green"] = 0.08,
		["ColorTop.blue"] = 0.08,
		["GlobalAlphaBottom"] = 0.2,
		["GlobalAlphaTop"] = 0.4,
		["SpriteLength"] = 0.3,
		["SpriteBaseWidth"] = 0.2,
		["SpriteTipWidth"] = 0.1,
		["FP.RampUpDuration"] = 75.0,
		["FP.HoldDuration"] = 400.0,
		["FP.RampDownDuration"] = 200.0,
		["FP.ColorBottom.red"] = 0.8,
		["FP.ColorBottom.green"] = 0.15,
		["FP.ColorBottom.blue"] = 0.15,
		["FP.ColorTop.red"] = 0.6,
		["FP.ColorTop.green"] = 0.08,
		["FP.ColorTop.blue"] = 0.08,
		["FP.GlobalAlphaBottom"] = 0.2,
		["FP.GlobalAlphaTop"] = 0.45,
		["FP.SpriteLength"] = 0.4,
		["FP.SpriteBaseWidth"] = 0.27,
		["FP.SpriteTipWidth"] = 0.1
	};

	public static IEnumerable<string> HitKeys => Vanilla.Keys.Select((string k) => "misc.DamageOverlay." + k);

	public static string Decode(byte[] b)
	{
		return Encoding.Latin1.GetString(b);
	}

	public static byte[] Encode(string s)
	{
		return Encoding.Latin1.GetBytes(s);
	}

	private static Regex LineRx(string key)
	{
		return new Regex("(?m)^(?<pre>[ \\t]*" + Regex.Escape(key) + "[ \\t]+)(?<val>-?[0-9]+(?:\\.[0-9]*)?f?)(?=[ \\t]*(?:\\r?$|[ \\t#/]))", RegexOptions.CultureInvariant);
	}

	public static List<string> Tokens(string text, string key)
	{
		return (from m in LineRx(key).Matches(text)
			select m.Groups["val"].Value).ToList();
	}

	public static double? Value(string text, string key)
	{
		string text2 = Tokens(text, key).FirstOrDefault();
		if (text2 != null)
		{
			return Parse(text2);
		}
		return null;
	}

	public static double? Parse(string token)
	{
		if (!double.TryParse(token.TrimEnd('f', 'F'), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return null;
		}
		return result;
	}

	public static string Format(double v, string sample)
	{
		bool flag = sample.EndsWith("f", StringComparison.OrdinalIgnoreCase);
		string text;
		if (!flag)
		{
			text = sample;
		}
		else
		{
			text = sample.Substring(0, sample.Length - 1);
		}
		string text2 = text;
		int num = text2.IndexOf('.');
		int num2 = ((num >= 0) ? (text2.Length - num - 1) : 0);
		string text3;
		if (num2 == 0 && num < 0)
		{
			text3 = ((Math.Abs(v - Math.Round(v)) < 1E-09) ? Math.Round(v).ToString("0", CultureInfo.InvariantCulture) : v.ToString("0.####", CultureInfo.InvariantCulture));
		}
		else
		{
			int i;
			for (i = Math.Max(num2, 0); i < 4 && Math.Abs(Math.Round(v, i) - v) > 1E-09; i++)
			{
			}
			text3 = v.ToString((i == 0) ? "0." : ("0." + new string('0', i)), CultureInfo.InvariantCulture);
		}
		if (!flag)
		{
			return text3;
		}
		return text3 + sample[sample.Length - 1];
	}

	public static bool Set(ref string text, string key, double v)
	{
		Regex regex = LineRx(key);
		if (!regex.IsMatch(text))
		{
			return false;
		}
		text = regex.Replace(text, (Match m) => m.Groups["pre"].Value + Format(v, m.Groups["val"].Value));
		return true;
	}

	private static void SetToken(ref string text, string key, string token)
	{
		text = LineRx(key).Replace(text, (Match m) => m.Groups["pre"].Value + token);
	}

	public static string Strip(string text, IEnumerable<FxVsJournalEntry> journal, List<string> kept)
	{
		foreach (FxVsJournalEntry j in journal)
		{
			List<string> list = Tokens(text, j.Key);
			if (list.Count != 0)
			{
				if (list.All((string t) => t == j.Wrote))
				{
					SetToken(ref text, j.Key, j.Before);
				}
				else
				{
					kept.Add(j.Key);
				}
			}
		}
		return text;
	}

	public static Dictionary<string, double> Wanted(FxScreenHitsPart? hits, FxKillPart? kill, IReadOnlyDictionary<string, double>? vanillaFile, bool lab = false)
	{
		Dictionary<string, double> want = new Dictionary<string, double>(StringComparer.Ordinal);
		if (hits != null)
		{
			foreach (string key in Vanilla.Keys)
			{
				want["misc.DamageOverlay." + key] = Van(key);
			}
			switch (hits.Mode)
			{
			case "quiet":
				Alpha("", 0.5);
				Alpha("FP.", 0.5);
				break;
			case "none":
				Alpha("", 0.0);
				Alpha("FP.", 0.0);
				break;
			case "donor":
			{
				SortedDictionary<string, double> keys = hits.Keys;
				if (keys == null)
				{
					break;
				}
				foreach (string item in FxHitsKeys.All)
				{
					double value2;
					double value3;
					if (keys.TryGetValue(item, out var value))
					{
						want["misc.DamageOverlay." + item] = value;
					}
					else if (vanillaFile != null && vanillaFile.TryGetValue("misc.DamageOverlay." + item, out value2))
					{
						want["misc.DamageOverlay." + item] = value2;
					}
					else if (Vanilla.TryGetValue(item, out value3))
					{
						want["misc.DamageOverlay." + item] = value3;
					}
				}
				break;
			}
			case "custom":
			{
				FxHitsCustom custom = hits.Custom;
				if (custom != null)
				{
					string[] array = ((!(custom.FirstPerson == "same")) ? new string[1] { "" } : new string[2] { "", "FP." });
					foreach (string text in array)
					{
						var (v, v2, v3) = FxDoc.Rgb(custom.Bottom);
						var (v4, v5, v6) = FxDoc.Rgb(custom.Top);
						want["misc.DamageOverlay." + text + "ColorBottom.red"] = Round3(v);
						want["misc.DamageOverlay." + text + "ColorBottom.green"] = Round3(v2);
						want["misc.DamageOverlay." + text + "ColorBottom.blue"] = Round3(v3);
						want["misc.DamageOverlay." + text + "ColorTop.red"] = Round3(v4);
						want["misc.DamageOverlay." + text + "ColorTop.green"] = Round3(v5);
						want["misc.DamageOverlay." + text + "ColorTop.blue"] = Round3(v6);
						Alpha(text, custom.Opacity / 0.4);
						want["misc.DamageOverlay." + text + "SpriteLength"] = Math.Min(0.95, Van(text + "SpriteLength") * custom.Size);
						want["misc.DamageOverlay." + text + "SpriteBaseWidth"] = Math.Min(1.2, Van(text + "SpriteBaseWidth") * custom.Size * custom.Spread);
						want["misc.DamageOverlay." + text + "SpriteTipWidth"] = Math.Min(1.2, Van(text + "SpriteTipWidth") * custom.Size * custom.Spread);
						want["misc.DamageOverlay." + text + "RampUpDuration"] = custom.RampUpMs;
						want["misc.DamageOverlay." + text + "HoldDuration"] = custom.HoldMs;
						want["misc.DamageOverlay." + text + "RampDownDuration"] = custom.RampDownMs;
					}
				}
				break;
			}
			}
		}
		int? num = kill?.EffectiveDurationMs(lab);
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			want["misc.PedKillOverlay.duration"] = valueOrDefault;
		}
		return want;
		void Alpha(string prefix, double mult)
		{
			want["misc.DamageOverlay." + prefix + "GlobalAlphaBottom"] = Math.Clamp(Van(prefix + "GlobalAlphaBottom") * mult, 0.0, 1.0);
			want["misc.DamageOverlay." + prefix + "GlobalAlphaTop"] = Math.Clamp(Van(prefix + "GlobalAlphaTop") * mult, 0.0, 1.0);
		}
		double Van(string k)
		{
			if (vanillaFile == null || !vanillaFile.TryGetValue("misc.DamageOverlay." + k, out var value4))
			{
				return Vanilla[k];
			}
			return value4;
		}
	}

	private static double Round3(double v)
	{
		return Math.Round(v, 3, MidpointRounding.AwayFromZero);
	}

	public static Dictionary<string, double> Read(string text)
	{
		Dictionary<string, double> dictionary = new Dictionary<string, double>(StringComparer.Ordinal);
		foreach (string item in HitKeys.Concat(FxHitsKeys.All.Select((string x) => "misc.DamageOverlay." + x)).Append("misc.PedKillOverlay.duration").Distinct(StringComparer.Ordinal))
		{
			double? num = Value(text, item);
			if (num.HasValue)
			{
				double valueOrDefault = num.GetValueOrDefault();
				dictionary[item] = valueOrDefault;
			}
		}
		return dictionary;
	}

	public static Result Apply(string baseText, IReadOnlyDictionary<string, double> want)
	{
		Result result = new Result
		{
			Text = baseText
		};
		foreach (var (text2, v) in want.OrderBy((KeyValuePair<string, double> kv) => kv.Key, StringComparer.Ordinal))
		{
			List<string> list = Tokens(result.Text, text2);
			if (list.Count == 0)
			{
				result.Missing.Add(text2);
				continue;
			}
			string text3 = result.Text;
			Set(ref text3, text2, v);
			List<string> list2 = Tokens(text3, text2);
			if (!list.SequenceEqual(list2, StringComparer.Ordinal))
			{
				result.Journal.Add(new FxVsJournalEntry
				{
					Key = text2,
					Before = list[0],
					Wrote = list2[0]
				});
				result.Keys++;
			}
			result.Text = text3;
		}
		if (result.Missing.Any((string k) => k.StartsWith("misc.DamageOverlay.", StringComparison.Ordinal)))
		{
			throw new FxException("hitsKeys", ("keys", string.Join(", ", result.Missing.Take(4))));
		}
		return result;
	}
}
