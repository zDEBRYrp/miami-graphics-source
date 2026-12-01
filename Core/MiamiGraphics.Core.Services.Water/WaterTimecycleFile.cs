using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Water;

public static class WaterTimecycleFile
{
	public const string Dir = "common/data/timecycle/";

	public const string Specular = "water_specular_intensity";

	public const string Reflection = "water_reflection";

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public static bool IsWeatherFile(string path)
	{
		if (path.StartsWith("common/data/timecycle/", StringComparison.OrdinalIgnoreCase) && path.IndexOf('/', "common/data/timecycle/".Length) < 0)
		{
			int length = "common/data/timecycle/".Length;
			if (path.Substring(length, path.Length - length).StartsWith("w_", StringComparison.OrdinalIgnoreCase))
			{
				return path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase);
			}
		}
		return false;
	}

	private static Regex Line(string name)
	{
		return new Regex("(<" + name + ">)([^<]*)(</" + name + ">)", RegexOptions.CultureInvariant);
	}

	public static double? Average(byte[] xml, string name)
	{
		string input = Encoding.UTF8.GetString(xml);
		List<double> list = new List<double>();
		foreach (Match item in Line(name).Matches(input))
		{
			string[] array = item.Groups[2].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
			for (int i = 0; i < array.Length; i++)
			{
				if (double.TryParse(array[i], NumberStyles.Float, Inv, out var result))
				{
					list.Add(result);
				}
			}
		}
		if (list.Count <= 0)
		{
			return null;
		}
		return list.Average();
	}

	public static byte[] Apply(byte[] xml, WaterProject p)
	{
		p = p.Normalized();
		string text = Encoding.UTF8.GetString(xml);
		string s = Scale(text, "water_specular_intensity", p.Specular, 200.0);
		s = Scale(s, "water_reflection", p.Reflection, 1.0);
		if (!(s == text))
		{
			return Encoding.UTF8.GetBytes(s);
		}
		return xml;
	}

	private static string Scale(string s, string name, double k, double max)
	{
		if (Math.Abs(k - 1.0) < 0.001)
		{
			return s;
		}
		return Line(name).Replace(s, (Match m) =>
		{
			IEnumerable<string> values = from x in m.Groups[2].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
				select (!double.TryParse(x, NumberStyles.Float, Inv, out var result)) ? x : Math.Clamp(result * k, 0.0, max).ToString("0.0000", Inv);
			return m.Groups[1].Value + " " + string.Join(" ", values) + m.Groups[3].Value;
		});
	}

	public static byte[]? RestoreFrom(byte[] live, byte[] reference)
	{
		string text = Encoding.UTF8.GetString(live);
		string input = Encoding.UTF8.GetString(reference);
		string text2 = text;
		string[] array = new string[2] { "water_specular_intensity", "water_reflection" };
		foreach (string name in array)
		{
			List<string> src = (from m in Line(name).Matches(input)
				select m.Value).ToList();
			List<Match> list = Line(name).Matches(text2).ToList();
			if (src.Count == 0 || src.Count != list.Count)
			{
				return null;
			}
			int i2 = 0;
			text2 = Line(name).Replace(text2, (Match _) => src[i2++]);
		}
		if (!(text2 == text))
		{
			return Encoding.UTF8.GetBytes(text2);
		}
		return live;
	}
}
