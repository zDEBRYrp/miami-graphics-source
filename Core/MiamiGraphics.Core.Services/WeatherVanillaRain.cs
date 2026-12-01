using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services;

public static class WeatherVanillaRain
{
	private static readonly string[] Emitters = new string[3] { "DropSettingName", "MistSettingName", "GroundSettingName" };

	private static readonly Regex ItemRx = new Regex("<Item>\\s*<Name>([^<]+)</Name>.*?</Item>", RegexOptions.Singleline | RegexOptions.CultureInvariant);

	private static readonly Regex RainRx = new Regex("<Rain value=\"([^\"]*)\"", RegexOptions.CultureInvariant);

	public static bool IsWeatherXml(string? target)
	{
		return target?.Replace('\\', '/').EndsWith("levels/gta5/weather.xml", StringComparison.OrdinalIgnoreCase) ?? false;
	}

	public static string Apply(string text, string? vanilla)
	{
		if (!string.IsNullOrEmpty(text))
		{
			string text2 = TweaksCoreShadow.VanillaRainPrimary(text, vanilla);
			if (text2 != null)
			{
				return text2;
			}
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		string text3 = ApplyMg(text, vanilla);
		if (!string.IsNullOrEmpty(text))
		{
			TweaksCoreShadow.VanillaRain(text, vanilla, text3, stopwatch.ElapsedMilliseconds);
		}
		return text3;
	}

	private static string ApplyMg(string text, string? vanilla)
	{
		if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(vanilla))
		{
			return text;
		}
		(int, int)? tuple = Section(vanilla, "WeatherTypes");
		(int, int)? tuple2 = Section(text, "WeatherTypes");
		if (!tuple.HasValue || !tuple2.HasValue)
		{
			return text;
		}
		Dictionary<string, (string Rain, Dictionary<string, string?> Emit)> rainy = new Dictionary<string, (string, Dictionary<string, string>)>(StringComparer.OrdinalIgnoreCase);
		foreach (Match item2 in ItemRx.Matches(vanilla.Substring(tuple.Value.Item1, tuple.Value.Item2)))
		{
			Match match2 = RainRx.Match(item2.Value);
			if (match2.Success && double.TryParse(match2.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && result > 0.0)
			{
				Dictionary<string, string> dictionary = new Dictionary<string, string>();
				string[] emitters = Emitters;
				foreach (string text2 in emitters)
				{
					dictionary[text2] = Tag(item2.Value, text2);
				}
				rainy[item2.Groups[1].Value.Trim()] = (match2.Groups[1].Value, dictionary);
			}
		}
		if (rainy.Count == 0)
		{
			return text;
		}
		HashSet<string> wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string text3 = ItemRx.Replace(text.Substring(tuple2.Value.Item1, tuple2.Value.Item2), (Match m) =>
		{
			if (!rainy.TryGetValue(m.Groups[1].Value.Trim(), out (string, Dictionary<string, string>) value))
			{
				return m.Value;
			}
			string text5 = m.Value;
			Match match5 = RainRx.Match(text5);
			if (match5.Success && (!double.TryParse(match5.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result2) || !(result2 > 0.0)))
			{
				text5 = RainRx.Replace(text5, "<Rain value=\"" + value.Item1 + "\"", 1);
			}
			foreach (var (text8, text9) in value.Item2)
			{
				if (text9 != null && text9.Length != 0 && !(text9 == "-"))
				{
					string text10 = Tag(text5, text8);
					if (text10 != null && text10.Length > 0 && text10 != "-")
					{
						wanted.Add(text10);
					}
					else
					{
						wanted.Add(text9);
						Regex regex = new Regex($"<{text8}>[^<]*</{text8}>|<{text8}\\s*/>", RegexOptions.CultureInvariant);
						text5 = (regex.IsMatch(text5) ? regex.Replace(text5, $"<{text8}>{text9}</{text8}>", 1) : text5.Insert(text5.LastIndexOf("</Item>", StringComparison.Ordinal), $"  <{text8}>{text9}</{text8}>\r\n    "));
					}
				}
			}
			return text5;
		});
		string text4 = text.Substring(0, tuple2.Value.Item1) + text3 + text.Substring(tuple2.Value.Item1 + tuple2.Value.Item2);
		(int, int)? tuple3 = Section(vanilla, "WeatherGpuFx");
		(int, int)? tuple4 = Section(text4, "WeatherGpuFx");
		if (!tuple3.HasValue || !tuple4.HasValue)
		{
			return text4;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (Match item3 in ItemRx.Matches(text4.Substring(tuple4.Value.Item1, tuple4.Value.Item2)))
		{
			hashSet.Add(item3.Groups[1].Value.Trim());
		}
		List<string> list = new List<string>();
		foreach (Match item4 in ItemRx.Matches(vanilla.Substring(tuple3.Value.Item1, tuple3.Value.Item2)))
		{
			string item = item4.Groups[1].Value.Trim();
			if (wanted.Contains(item) && hashSet.Add(item))
			{
				list.Add(item4.Value);
			}
		}
		if (list.Count == 0)
		{
			return text4;
		}
		int startIndex = tuple4.Value.Item1 + tuple4.Value.Item2;
		return text4.Insert(startIndex, string.Join("\r\n  ", list) + "\r\n  ");
	}

	private static (int Start, int Length)? Section(string x, string name)
	{
		int num = x.IndexOf("<" + name + ">", StringComparison.Ordinal);
		if (num < 0)
		{
			return null;
		}
		num += name.Length + 2;
		int num2 = x.IndexOf("</" + name + ">", num, StringComparison.Ordinal);
		if (num2 >= 0)
		{
			return (num, num2 - num);
		}
		return null;
	}

	private static string? Tag(string item, string tag)
	{
		Match match = Regex.Match(item, $"<{tag}>([^<]*)</{tag}>|<{tag}\\s*/>", RegexOptions.CultureInvariant);
		if (!match.Success)
		{
			return null;
		}
		return match.Groups[1].Value;
	}
}
