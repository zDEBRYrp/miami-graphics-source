using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.KillFx;

public static class KillFxScanner
{
	private static readonly Regex ModifierBlock = new Regex("<modifier\\s+name=\"(?<name>[^\"]+)\"[^>]*?(?:/>|>[\\s\\S]*?</modifier>)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex VarLine = new Regex("<(?<var>[a-z0-9_]+)>\\s*(?<a>-?[0-9.]+)(?:\\s+(?<b>-?[0-9.]+))?\\s*</\\k<var>>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public static KillFxInfo Scan(IEnumerable<(string FileName, string Xml)> modsFiles, bool shipsMods4)
	{
		List<KillFxOccurrence> list = new List<KillFxOccurrence>();
		List<string> list2 = new List<string>();
		string text = null;
		bool flag = false;
		foreach (var item3 in modsFiles.OrderBy(((string FileName, string Xml) f) => f.FileName, StringComparer.OrdinalIgnoreCase))
		{
			string item = item3.FileName;
			string item2 = item3.Xml;
			int num = 0;
			foreach (Match item4 in ModifierBlock.Matches(item2))
			{
				string value = item4.Groups["name"].Value;
				if (string.Equals(value, "hud_def_desat_cold_kill", StringComparison.OrdinalIgnoreCase))
				{
					list.Add(new KillFxOccurrence(item, num));
					list2.Add(item4.Value);
				}
				else if (string.Equals(value, "hud_def_lensdistortion_subtle", StringComparison.OrdinalIgnoreCase) && !flag)
				{
					flag = true;
					text = item4.Value;
				}
				num++;
			}
		}
		string lensStatus;
		if (flag)
		{
			if (Vars(text).Count != 0)
			{
				lensStatus = (SameVars(text, "<modifier name=\"hud_def_lensdistortion_subtle\" numMods=\"2\" userFlags=\"0\">\r\n    <lens_dist_coeff>-0.100 0.000</lens_dist_coeff>\r\n    <chrom_aberration_coeff>-0.050 0.000</chrom_aberration_coeff>\r\n  </modifier>") ? "vanilla" : "custom");
			}
			else
			{
				lensStatus = "empty";
			}
		}
		else
		{
			lensStatus = (shipsMods4 ? "missing" : "vanilla");
		}
		if (list.Count == 0)
		{
			if (!shipsMods4)
			{
				return new KillFxInfo("vanilla", list, "<modifier name=\"hud_def_desat_cold_kill\" numMods=\"30\" userFlags=\"0\">\r\n    <postfx_correct_col_r>1.000 0.000</postfx_correct_col_r>\r\n    <postfx_correct_col_g>1.000 0.000</postfx_correct_col_g>\r\n    <postfx_correct_col_b>1.000 0.000</postfx_correct_col_b>\r\n    <postfx_correct_cutoff>0.000 0.000</postfx_correct_cutoff>\r\n    <postfx_shift_col_r>0.220 1.000</postfx_shift_col_r>\r\n    <postfx_shift_col_g>0.667 1.000</postfx_shift_col_g>\r\n    <postfx_shift_col_b>1.000 1.000</postfx_shift_col_b>\r\n    <postfx_shift_cutoff>0.150 0.000</postfx_shift_cutoff>\r\n    <postfx_desaturation>0.500 0.000</postfx_desaturation>\r\n    <postfx_tonemap_filmic_override_dark>1.000 0.000</postfx_tonemap_filmic_override_dark>\r\n    <postfx_tonemap_filmic_exposure_dark>1.000 0.000</postfx_tonemap_filmic_exposure_dark>\r\n    <postfx_tonemap_filmic_a>1.000 0.000</postfx_tonemap_filmic_a>\r\n    <postfx_tonemap_filmic_b>0.235 0.000</postfx_tonemap_filmic_b>\r\n    <postfx_tonemap_filmic_c>0.383 0.000</postfx_tonemap_filmic_c>\r\n    <postfx_tonemap_filmic_d>0.395 0.000</postfx_tonemap_filmic_d>\r\n    <postfx_tonemap_filmic_e>0.010 0.000</postfx_tonemap_filmic_e>\r\n    <postfx_tonemap_filmic_f>0.300 0.000</postfx_tonemap_filmic_f>\r\n    <postfx_tonemap_filmic_w>4.000 0.000</postfx_tonemap_filmic_w>\r\n    <postfx_tonemap_filmic_override_bright>1.000 0.000</postfx_tonemap_filmic_override_bright>\r\n    <postfx_tonemap_filmic_exposure_bright>-2.000 0.000</postfx_tonemap_filmic_exposure_bright>\r\n    <postfx_tonemap_filmic_a_bright>0.572 0.000</postfx_tonemap_filmic_a_bright>\r\n    <postfx_tonemap_filmic_b_bright>0.300 0.000</postfx_tonemap_filmic_b_bright>\r\n    <postfx_tonemap_filmic_c_bright>0.103 0.000</postfx_tonemap_filmic_c_bright>\r\n    <postfx_tonemap_filmic_d_bright>0.225 0.000</postfx_tonemap_filmic_d_bright>\r\n    <postfx_tonemap_filmic_e_bright>0.010 0.000</postfx_tonemap_filmic_e_bright>\r\n    <postfx_tonemap_filmic_f_bright>0.300 0.000</postfx_tonemap_filmic_f_bright>\r\n    <postfx_tonemap_filmic_w_bright>4.000 0.000</postfx_tonemap_filmic_w_bright>\r\n    <lens_artefacts_intensity>1.000 0.000</lens_artefacts_intensity>\r\n    <lens_artefacts_min_exp_intensity>2.000 0.000</lens_artefacts_min_exp_intensity>\r\n    <lens_artefacts_max_exp_intensity>1.000 0.000</lens_artefacts_max_exp_intensity>\r\n  </modifier>", Looks("<modifier name=\"hud_def_desat_cold_kill\" numMods=\"30\" userFlags=\"0\">\r\n    <postfx_correct_col_r>1.000 0.000</postfx_correct_col_r>\r\n    <postfx_correct_col_g>1.000 0.000</postfx_correct_col_g>\r\n    <postfx_correct_col_b>1.000 0.000</postfx_correct_col_b>\r\n    <postfx_correct_cutoff>0.000 0.000</postfx_correct_cutoff>\r\n    <postfx_shift_col_r>0.220 1.000</postfx_shift_col_r>\r\n    <postfx_shift_col_g>0.667 1.000</postfx_shift_col_g>\r\n    <postfx_shift_col_b>1.000 1.000</postfx_shift_col_b>\r\n    <postfx_shift_cutoff>0.150 0.000</postfx_shift_cutoff>\r\n    <postfx_desaturation>0.500 0.000</postfx_desaturation>\r\n    <postfx_tonemap_filmic_override_dark>1.000 0.000</postfx_tonemap_filmic_override_dark>\r\n    <postfx_tonemap_filmic_exposure_dark>1.000 0.000</postfx_tonemap_filmic_exposure_dark>\r\n    <postfx_tonemap_filmic_a>1.000 0.000</postfx_tonemap_filmic_a>\r\n    <postfx_tonemap_filmic_b>0.235 0.000</postfx_tonemap_filmic_b>\r\n    <postfx_tonemap_filmic_c>0.383 0.000</postfx_tonemap_filmic_c>\r\n    <postfx_tonemap_filmic_d>0.395 0.000</postfx_tonemap_filmic_d>\r\n    <postfx_tonemap_filmic_e>0.010 0.000</postfx_tonemap_filmic_e>\r\n    <postfx_tonemap_filmic_f>0.300 0.000</postfx_tonemap_filmic_f>\r\n    <postfx_tonemap_filmic_w>4.000 0.000</postfx_tonemap_filmic_w>\r\n    <postfx_tonemap_filmic_override_bright>1.000 0.000</postfx_tonemap_filmic_override_bright>\r\n    <postfx_tonemap_filmic_exposure_bright>-2.000 0.000</postfx_tonemap_filmic_exposure_bright>\r\n    <postfx_tonemap_filmic_a_bright>0.572 0.000</postfx_tonemap_filmic_a_bright>\r\n    <postfx_tonemap_filmic_b_bright>0.300 0.000</postfx_tonemap_filmic_b_bright>\r\n    <postfx_tonemap_filmic_c_bright>0.103 0.000</postfx_tonemap_filmic_c_bright>\r\n    <postfx_tonemap_filmic_d_bright>0.225 0.000</postfx_tonemap_filmic_d_bright>\r\n    <postfx_tonemap_filmic_e_bright>0.010 0.000</postfx_tonemap_filmic_e_bright>\r\n    <postfx_tonemap_filmic_f_bright>0.300 0.000</postfx_tonemap_filmic_f_bright>\r\n    <postfx_tonemap_filmic_w_bright>4.000 0.000</postfx_tonemap_filmic_w_bright>\r\n    <lens_artefacts_intensity>1.000 0.000</lens_artefacts_intensity>\r\n    <lens_artefacts_min_exp_intensity>2.000 0.000</lens_artefacts_min_exp_intensity>\r\n    <lens_artefacts_max_exp_intensity>1.000 0.000</lens_artefacts_max_exp_intensity>\r\n  </modifier>"), MainColor("<modifier name=\"hud_def_desat_cold_kill\" numMods=\"30\" userFlags=\"0\">\r\n    <postfx_correct_col_r>1.000 0.000</postfx_correct_col_r>\r\n    <postfx_correct_col_g>1.000 0.000</postfx_correct_col_g>\r\n    <postfx_correct_col_b>1.000 0.000</postfx_correct_col_b>\r\n    <postfx_correct_cutoff>0.000 0.000</postfx_correct_cutoff>\r\n    <postfx_shift_col_r>0.220 1.000</postfx_shift_col_r>\r\n    <postfx_shift_col_g>0.667 1.000</postfx_shift_col_g>\r\n    <postfx_shift_col_b>1.000 1.000</postfx_shift_col_b>\r\n    <postfx_shift_cutoff>0.150 0.000</postfx_shift_cutoff>\r\n    <postfx_desaturation>0.500 0.000</postfx_desaturation>\r\n    <postfx_tonemap_filmic_override_dark>1.000 0.000</postfx_tonemap_filmic_override_dark>\r\n    <postfx_tonemap_filmic_exposure_dark>1.000 0.000</postfx_tonemap_filmic_exposure_dark>\r\n    <postfx_tonemap_filmic_a>1.000 0.000</postfx_tonemap_filmic_a>\r\n    <postfx_tonemap_filmic_b>0.235 0.000</postfx_tonemap_filmic_b>\r\n    <postfx_tonemap_filmic_c>0.383 0.000</postfx_tonemap_filmic_c>\r\n    <postfx_tonemap_filmic_d>0.395 0.000</postfx_tonemap_filmic_d>\r\n    <postfx_tonemap_filmic_e>0.010 0.000</postfx_tonemap_filmic_e>\r\n    <postfx_tonemap_filmic_f>0.300 0.000</postfx_tonemap_filmic_f>\r\n    <postfx_tonemap_filmic_w>4.000 0.000</postfx_tonemap_filmic_w>\r\n    <postfx_tonemap_filmic_override_bright>1.000 0.000</postfx_tonemap_filmic_override_bright>\r\n    <postfx_tonemap_filmic_exposure_bright>-2.000 0.000</postfx_tonemap_filmic_exposure_bright>\r\n    <postfx_tonemap_filmic_a_bright>0.572 0.000</postfx_tonemap_filmic_a_bright>\r\n    <postfx_tonemap_filmic_b_bright>0.300 0.000</postfx_tonemap_filmic_b_bright>\r\n    <postfx_tonemap_filmic_c_bright>0.103 0.000</postfx_tonemap_filmic_c_bright>\r\n    <postfx_tonemap_filmic_d_bright>0.225 0.000</postfx_tonemap_filmic_d_bright>\r\n    <postfx_tonemap_filmic_e_bright>0.010 0.000</postfx_tonemap_filmic_e_bright>\r\n    <postfx_tonemap_filmic_f_bright>0.300 0.000</postfx_tonemap_filmic_f_bright>\r\n    <postfx_tonemap_filmic_w_bright>4.000 0.000</postfx_tonemap_filmic_w_bright>\r\n    <lens_artefacts_intensity>1.000 0.000</lens_artefacts_intensity>\r\n    <lens_artefacts_min_exp_intensity>2.000 0.000</lens_artefacts_min_exp_intensity>\r\n    <lens_artefacts_max_exp_intensity>1.000 0.000</lens_artefacts_max_exp_intensity>\r\n  </modifier>"), lensStatus);
			}
			return new KillFxInfo("removed", list, null, Array.Empty<string>(), null, lensStatus);
		}
		int num2 = list2.Select(Normalize).Distinct(StringComparer.Ordinal).Count();
		string text2 = list2[0];
		string status;
		if (num2 > 1)
		{
			status = "conflict";
		}
		else
		{
			status = (SameVars(text2, "<modifier name=\"hud_def_desat_cold_kill\" numMods=\"30\" userFlags=\"0\">\r\n    <postfx_correct_col_r>1.000 0.000</postfx_correct_col_r>\r\n    <postfx_correct_col_g>1.000 0.000</postfx_correct_col_g>\r\n    <postfx_correct_col_b>1.000 0.000</postfx_correct_col_b>\r\n    <postfx_correct_cutoff>0.000 0.000</postfx_correct_cutoff>\r\n    <postfx_shift_col_r>0.220 1.000</postfx_shift_col_r>\r\n    <postfx_shift_col_g>0.667 1.000</postfx_shift_col_g>\r\n    <postfx_shift_col_b>1.000 1.000</postfx_shift_col_b>\r\n    <postfx_shift_cutoff>0.150 0.000</postfx_shift_cutoff>\r\n    <postfx_desaturation>0.500 0.000</postfx_desaturation>\r\n    <postfx_tonemap_filmic_override_dark>1.000 0.000</postfx_tonemap_filmic_override_dark>\r\n    <postfx_tonemap_filmic_exposure_dark>1.000 0.000</postfx_tonemap_filmic_exposure_dark>\r\n    <postfx_tonemap_filmic_a>1.000 0.000</postfx_tonemap_filmic_a>\r\n    <postfx_tonemap_filmic_b>0.235 0.000</postfx_tonemap_filmic_b>\r\n    <postfx_tonemap_filmic_c>0.383 0.000</postfx_tonemap_filmic_c>\r\n    <postfx_tonemap_filmic_d>0.395 0.000</postfx_tonemap_filmic_d>\r\n    <postfx_tonemap_filmic_e>0.010 0.000</postfx_tonemap_filmic_e>\r\n    <postfx_tonemap_filmic_f>0.300 0.000</postfx_tonemap_filmic_f>\r\n    <postfx_tonemap_filmic_w>4.000 0.000</postfx_tonemap_filmic_w>\r\n    <postfx_tonemap_filmic_override_bright>1.000 0.000</postfx_tonemap_filmic_override_bright>\r\n    <postfx_tonemap_filmic_exposure_bright>-2.000 0.000</postfx_tonemap_filmic_exposure_bright>\r\n    <postfx_tonemap_filmic_a_bright>0.572 0.000</postfx_tonemap_filmic_a_bright>\r\n    <postfx_tonemap_filmic_b_bright>0.300 0.000</postfx_tonemap_filmic_b_bright>\r\n    <postfx_tonemap_filmic_c_bright>0.103 0.000</postfx_tonemap_filmic_c_bright>\r\n    <postfx_tonemap_filmic_d_bright>0.225 0.000</postfx_tonemap_filmic_d_bright>\r\n    <postfx_tonemap_filmic_e_bright>0.010 0.000</postfx_tonemap_filmic_e_bright>\r\n    <postfx_tonemap_filmic_f_bright>0.300 0.000</postfx_tonemap_filmic_f_bright>\r\n    <postfx_tonemap_filmic_w_bright>4.000 0.000</postfx_tonemap_filmic_w_bright>\r\n    <lens_artefacts_intensity>1.000 0.000</lens_artefacts_intensity>\r\n    <lens_artefacts_min_exp_intensity>2.000 0.000</lens_artefacts_min_exp_intensity>\r\n    <lens_artefacts_max_exp_intensity>1.000 0.000</lens_artefacts_max_exp_intensity>\r\n  </modifier>") ? "vanilla" : "custom");
		}
		return new KillFxInfo(status, list, text2, Looks(text2), MainColor(text2), lensStatus);
	}

	public static Dictionary<string, (double A, double B)> Vars(string block)
	{
		Dictionary<string, (double, double)> dictionary = new Dictionary<string, (double, double)>(StringComparer.OrdinalIgnoreCase);
		foreach (Match item in VarLine.Matches(block))
		{
			double.TryParse(item.Groups["a"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result);
			double result2 = 0.0;
			if (item.Groups["b"].Success)
			{
				double.TryParse(item.Groups["b"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out result2);
			}
			dictionary[item.Groups["var"].Value] = (result, result2);
		}
		return dictionary;
	}

	private static bool SameVars(string x, string y)
	{
		Dictionary<string, (double, double)> dictionary = Vars(x);
		Dictionary<string, (double, double)> dictionary2 = Vars(y);
		if (dictionary.Count != dictionary2.Count)
		{
			return false;
		}
		foreach (var (key, tuple2) in dictionary)
		{
			if (!dictionary2.TryGetValue(key, out var value))
			{
				return false;
			}
			if (Math.Abs(tuple2.Item1 - value.Item1) > 0.001 || Math.Abs(tuple2.Item2 - value.Item2) > 0.001)
			{
				return false;
			}
		}
		return true;
	}

	private static string Normalize(string block)
	{
		return string.Join(";", from kv in Vars(block).OrderBy((KeyValuePair<string, (double A, double B)> kv) => kv.Key, StringComparer.OrdinalIgnoreCase)
			select kv.Key.ToLowerInvariant() + "=" + Math.Round(kv.Value.A, 3).ToString(CultureInfo.InvariantCulture) + "/" + Math.Round(kv.Value.B, 3).ToString(CultureInfo.InvariantCulture));
	}

	public static IReadOnlyList<string> Looks(string block)
	{
		Dictionary<string, (double A, double B)> v = Vars(block);
		if (v.Count == 0)
		{
			return new string[1] { "empty" };
		}
		List<string> tags = new List<string>();
		Tag("grad_top", (string k) => k.StartsWith("postfx_grad_top", StringComparison.OrdinalIgnoreCase));
		Tag("grad_bottom", (string k) => k.StartsWith("postfx_grad_bottom", StringComparison.OrdinalIgnoreCase) || k.StartsWith("postfx_grad_middle_bottom", StringComparison.OrdinalIgnoreCase));
		Tag("shift", (string k) => k.StartsWith("postfx_shift", StringComparison.OrdinalIgnoreCase));
		Tag("correct", (string k) => k.StartsWith("postfx_correct", StringComparison.OrdinalIgnoreCase));
		Tag("desat", (string k) => k.Equals("postfx_desaturation", StringComparison.OrdinalIgnoreCase));
		Tag("tonemap", (string k) => k.StartsWith("postfx_tonemap", StringComparison.OrdinalIgnoreCase) || k.StartsWith("postfx_exposure", StringComparison.OrdinalIgnoreCase));
		Tag("vignette", (string k) => k.StartsWith("postfx_vignetting", StringComparison.OrdinalIgnoreCase));
		Tag("fog", (string k) => k.StartsWith("fog_", StringComparison.OrdinalIgnoreCase));
		Tag("lens", (string k) => k.StartsWith("lens_", StringComparison.OrdinalIgnoreCase) || k.StartsWith("chrom_", StringComparison.OrdinalIgnoreCase));
		Tag("blur", (string k) => k.Contains("blur", StringComparison.OrdinalIgnoreCase));
		Tag("temperature", (string k) => k.Equals("temperature", StringComparison.OrdinalIgnoreCase));
		return tags;
		void Tag(string t, Func<string, bool> pred)
		{
			if (v.Keys.Any(pred) && !tags.Contains(t))
			{
				tags.Add(t);
			}
		}
	}

	public static double[]? MainColor(string block)
	{
		Dictionary<string, (double, double)> dictionary = Vars(block);
		string[] array = new string[3] { "postfx_grad_top_col_", "postfx_grad_bottom_col_", "postfx_shift_col_" };
		foreach (string text in array)
		{
			if (dictionary.TryGetValue(text + "r", out var value) && dictionary.TryGetValue(text + "g", out var value2) && dictionary.TryGetValue(text + "b", out var value3))
			{
				return new double[3] { value.Item1, value2.Item1, value3.Item1 };
			}
		}
		return null;
	}
}
