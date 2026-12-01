using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services.KillFx;

public static class KillFxLinesComposer
{
	public const int MaxLines = 96;

	public const double IntensityMax = 2.0;

	public const int MaxImportBytes = 8388608;

	public static readonly (double Min, double Max) DurationMs = (Min: 60.0, Max: 5000.0);

	public static readonly Regex VarRx = new Regex("^[a-z][a-z0-9_]{0,63}$", RegexOptions.CultureInvariant);

	public static readonly Regex TokenRx = new Regex("^-?[0-9]{1,9}(?:\\.[0-9]{1,8})?$", RegexOptions.CultureInvariant);

	private static readonly Regex VarLine = new Regex("<(?<var>[A-Za-z0-9_]+)>\\s*(?<a>[-+0-9.eE]+)(?:\\s+(?<b>[-+0-9.eE]+))?\\s*</\\k<var>>", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static readonly IReadOnlySet<string> KnownVars = LoadVars();

	public static readonly IReadOnlyDictionary<string, (double Neutral, double Min, double Max)> Neutral = BuildNeutral();

	private static HashSet<string> LoadVars()
	{
		Assembly executingAssembly = Assembly.GetExecutingAssembly();
		string name = executingAssembly.GetManifestResourceNames().First((string n) => n.EndsWith("tc_vars.txt", StringComparison.OrdinalIgnoreCase));
		using Stream stream = executingAssembly.GetManifestResourceStream(name);
		using StreamReader streamReader = new StreamReader(stream);
		return streamReader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
	}

	private static Dictionary<string, (double, double, double)> BuildNeutral()
	{
		Dictionary<string, (double, double, double)> dictionary = new Dictionary<string, (double, double, double)>(StringComparer.Ordinal);
		string[] array = new string[5] { "postfx_grad_top_col", "postfx_grad_middle_col", "postfx_grad_bottom_col", "postfx_shift_col", "postfx_correct_col" };
		foreach (string text in array)
		{
			string[] array2 = new string[3] { "_r", "_g", "_b" };
			foreach (string text2 in array2)
			{
				dictionary[text + text2] = (1.0, 0.0, 10.0);
			}
		}
		dictionary["postfx_desaturation"] = (1.0, 0.0, 4.0);
		dictionary["postfx_exposure"] = (0.0, -10.0, 10.0);
		dictionary["postfx_vignetting_intensity"] = (0.0, 0.0, 4.0);
		dictionary["postfx_noise"] = (0.0, 0.0, 2.0);
		dictionary["postfx_scanlineintensity"] = (0.0, 0.0, 4.0);
		dictionary["screen_blur_intensity"] = (0.0, 0.0, 4.0);
		dictionary["blur_vignetting_intensity"] = (0.0, 0.0, 4.0);
		dictionary["lens_dist_coeff"] = (0.0, -2.0, 2.0);
		dictionary["lens_dist_cube_coeff"] = (0.0, -2.0, 2.0);
		dictionary["chrom_aberration_coeff"] = (0.0, -2.0, 2.0);
		dictionary["chrom_aberration_coeff2"] = (0.0, -2.0, 2.0);
		return dictionary;
	}

	public static double GridIntensity(double v)
	{
		if (double.IsNaN(v) || double.IsInfinity(v))
		{
			return 1.0;
		}
		v = Math.Clamp(v, 0.0, 2.0);
		return Math.Floor(v * 100.0 + 0.5) / 100.0;
	}

	public static string Num(double v)
	{
		return v.ToString("0.0000", CultureInfo.InvariantCulture);
	}

	public static string? NormToken(string? t)
	{
		if (t == null)
		{
			return null;
		}
		t = t.Trim();
		if (TokenRx.IsMatch(t))
		{
			return t;
		}
		if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || !double.IsFinite(result) || Math.Abs(result) > 1000000000.0)
		{
			return null;
		}
		return Num(result);
	}

	public static string Scale(string var, string token, double k)
	{
		if (Math.Abs(k - 1.0) < 1E-09 || !Neutral.TryGetValue(var, out (double, double, double) value))
		{
			return token;
		}
		if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return token;
		}
		return Num(Math.Clamp(value.Item1 + (result - value.Item1) * k, value.Item2, value.Item3));
	}

	public static string Block(string name, IReadOnlyList<KillFxLine> lines, double k)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("<modifier name=\"").Append(name).Append("\" numMods=\"")
			.Append(lines.Count.ToString(CultureInfo.InvariantCulture))
			.Append("\" userFlags=\"0\">\n");
		foreach (KillFxLine line in lines)
		{
			stringBuilder.Append("    <").Append(line.Var).Append('>')
				.Append(Scale(line.Var, line.A, k))
				.Append(' ')
				.Append(line.B)
				.Append("</")
				.Append(line.Var)
				.Append(">\n");
		}
		stringBuilder.Append("  </modifier>");
		return stringBuilder.ToString();
	}

	public static Dictionary<string, string> BlocksCs(KillFxLines fx)
	{
		double k = GridIntensity(fx.Intensity);
		return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			["hud_def_desat_cold_kill"] = Block("hud_def_desat_cold_kill", fx.Flash, k),
			["hud_def_lensdistortion_subtle"] = Block("hud_def_lensdistortion_subtle", fx.Lens, k)
		};
	}

	public static Dictionary<string, string> Blocks(KillFxLines fx)
	{
		return FxHudPrimary.TryKillLines(fx) ?? BlocksCs(fx);
	}

	public static List<KillFxLine> Lines(string? block, out int dropped)
	{
		dropped = 0;
		List<KillFxLine> list = new List<KillFxLine>();
		if (string.IsNullOrEmpty(block))
		{
			return list;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (Match item in VarLine.Matches(block))
		{
			string text = item.Groups["var"].Value.ToLowerInvariant();
			string text2 = NormToken(item.Groups["a"].Value);
			string text3 = (item.Groups["b"].Success ? NormToken(item.Groups["b"].Value) : "0.000");
			if (!KnownVars.Contains(text) || text2 == null || text3 == null || !hashSet.Add(text) || list.Count >= 96)
			{
				dropped++;
			}
			else
			{
				list.Add(new KillFxLine(text, text2, text3));
			}
		}
		return list;
	}

	public static KillFxLines FromBlocks(string? flash, string? lens, out int dropped)
	{
		List<KillFxLine> flash2 = Lines(flash, out var dropped2);
		List<KillFxLine> lens2 = Lines(lens, out var dropped3);
		dropped = dropped2 + dropped3;
		return new KillFxLines
		{
			Flash = flash2,
			Lens = lens2,
			Intensity = 1.0
		};
	}

	public static KillFxLines FromSpec(KillFxSpec spec)
	{
		Dictionary<string, string> dictionary = KillFxComposer.Build(spec);
		int dropped;
		return FromBlocks(dictionary["hud_def_desat_cold_kill"], dictionary["hud_def_lensdistortion_subtle"], out dropped);
	}

	public static KillFxLines? Parse(JsonElement e)
	{
		if (e.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		JsonElement value;
		return new KillFxLines
		{
			Flash = ParseList(e, "flash"),
			Lens = ParseList(e, "lens"),
			Intensity = ((e.TryGetProperty("intensity", out value) && value.ValueKind == JsonValueKind.Number) ? GridIntensity(value.GetDouble()) : 1.0)
		};
	}

	private static List<KillFxLine> ParseList(JsonElement e, string name)
	{
		List<KillFxLine> list = new List<KillFxLine>();
		if (!e.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return list;
		}
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (JsonElement item in value.EnumerateArray())
		{
			if (list.Count >= 96)
			{
				break;
			}
			if (item.ValueKind == JsonValueKind.Array && item.GetArrayLength() == 3)
			{
				string text = ((item[0].ValueKind == JsonValueKind.String) ? item[0].GetString() : null);
				string text2 = Tok(item[1]);
				string text3 = Tok(item[2]);
				if (text != null && KnownVars.Contains(text) && text2 != null && text3 != null && hashSet.Add(text))
				{
					list.Add(new KillFxLine(text, text2, text3));
				}
			}
		}
		return list;
	}

	private static string? Tok(JsonElement x)
	{
		switch (x.ValueKind)
		{
		case JsonValueKind.String:
		{
			string text = x.GetString();
			return (text != null && TokenRx.IsMatch(text)) ? text : null;
		}
		case JsonValueKind.Number:
			return NormToken(x.GetDouble().ToString("R", CultureInfo.InvariantCulture));
		default:
			return null;
		}
	}

	public static SortedDictionary<string, object?> Tree(KillFxLines fx)
	{
		return new SortedDictionary<string, object>(StringComparer.Ordinal)
		{
			["flash"] = ((IEnumerable<KillFxLine>)fx.Flash).Select((Func<KillFxLine, object>)((KillFxLine l) => new List<object> { l.Var, l.A, l.B })).ToList(),
			["intensity"] = GridIntensity(fx.Intensity),
			["lens"] = ((IEnumerable<KillFxLine>)fx.Lens).Select((Func<KillFxLine, object>)((KillFxLine l) => new List<object> { l.Var, l.A, l.B })).ToList()
		};
	}
}
