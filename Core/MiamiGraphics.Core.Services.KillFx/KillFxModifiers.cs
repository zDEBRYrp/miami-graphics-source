using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services.KillFx;

public static class KillFxModifiers
{
	public const string Flash = "hud_def_desat_cold_kill";

	public const string Lens = "hud_def_lensdistortion_subtle";

	public static readonly IReadOnlyCollection<string> Names = new string[2] { "hud_def_desat_cold_kill", "hud_def_lensdistortion_subtle" };

	public const string VanillaFlashBlock = "<modifier name=\"hud_def_desat_cold_kill\" numMods=\"30\" userFlags=\"0\">\r\n    <postfx_correct_col_r>1.000 0.000</postfx_correct_col_r>\r\n    <postfx_correct_col_g>1.000 0.000</postfx_correct_col_g>\r\n    <postfx_correct_col_b>1.000 0.000</postfx_correct_col_b>\r\n    <postfx_correct_cutoff>0.000 0.000</postfx_correct_cutoff>\r\n    <postfx_shift_col_r>0.220 1.000</postfx_shift_col_r>\r\n    <postfx_shift_col_g>0.667 1.000</postfx_shift_col_g>\r\n    <postfx_shift_col_b>1.000 1.000</postfx_shift_col_b>\r\n    <postfx_shift_cutoff>0.150 0.000</postfx_shift_cutoff>\r\n    <postfx_desaturation>0.500 0.000</postfx_desaturation>\r\n    <postfx_tonemap_filmic_override_dark>1.000 0.000</postfx_tonemap_filmic_override_dark>\r\n    <postfx_tonemap_filmic_exposure_dark>1.000 0.000</postfx_tonemap_filmic_exposure_dark>\r\n    <postfx_tonemap_filmic_a>1.000 0.000</postfx_tonemap_filmic_a>\r\n    <postfx_tonemap_filmic_b>0.235 0.000</postfx_tonemap_filmic_b>\r\n    <postfx_tonemap_filmic_c>0.383 0.000</postfx_tonemap_filmic_c>\r\n    <postfx_tonemap_filmic_d>0.395 0.000</postfx_tonemap_filmic_d>\r\n    <postfx_tonemap_filmic_e>0.010 0.000</postfx_tonemap_filmic_e>\r\n    <postfx_tonemap_filmic_f>0.300 0.000</postfx_tonemap_filmic_f>\r\n    <postfx_tonemap_filmic_w>4.000 0.000</postfx_tonemap_filmic_w>\r\n    <postfx_tonemap_filmic_override_bright>1.000 0.000</postfx_tonemap_filmic_override_bright>\r\n    <postfx_tonemap_filmic_exposure_bright>-2.000 0.000</postfx_tonemap_filmic_exposure_bright>\r\n    <postfx_tonemap_filmic_a_bright>0.572 0.000</postfx_tonemap_filmic_a_bright>\r\n    <postfx_tonemap_filmic_b_bright>0.300 0.000</postfx_tonemap_filmic_b_bright>\r\n    <postfx_tonemap_filmic_c_bright>0.103 0.000</postfx_tonemap_filmic_c_bright>\r\n    <postfx_tonemap_filmic_d_bright>0.225 0.000</postfx_tonemap_filmic_d_bright>\r\n    <postfx_tonemap_filmic_e_bright>0.010 0.000</postfx_tonemap_filmic_e_bright>\r\n    <postfx_tonemap_filmic_f_bright>0.300 0.000</postfx_tonemap_filmic_f_bright>\r\n    <postfx_tonemap_filmic_w_bright>4.000 0.000</postfx_tonemap_filmic_w_bright>\r\n    <lens_artefacts_intensity>1.000 0.000</lens_artefacts_intensity>\r\n    <lens_artefacts_min_exp_intensity>2.000 0.000</lens_artefacts_min_exp_intensity>\r\n    <lens_artefacts_max_exp_intensity>1.000 0.000</lens_artefacts_max_exp_intensity>\r\n  </modifier>";

	public const string VanillaLensBlock = "<modifier name=\"hud_def_lensdistortion_subtle\" numMods=\"2\" userFlags=\"0\">\r\n    <lens_dist_coeff>-0.100 0.000</lens_dist_coeff>\r\n    <chrom_aberration_coeff>-0.050 0.000</chrom_aberration_coeff>\r\n  </modifier>";

	public static bool IsKillModifier(string name)
	{
		if (!string.Equals(name, "hud_def_desat_cold_kill", StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(name, "hud_def_lensdistortion_subtle", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static Dictionary<string, string> WithoutKill(IReadOnlyDictionary<string, string> blocks)
	{
		return blocks.Where((KeyValuePair<string, string> kv) => !IsKillModifier(kv.Key)).ToDictionary((KeyValuePair<string, string> kv) => kv.Key, (KeyValuePair<string, string> kv) => kv.Value, StringComparer.OrdinalIgnoreCase);
	}

	public static Dictionary<string, string> OnlyKill(IReadOnlyDictionary<string, string> blocks)
	{
		return blocks.Where((KeyValuePair<string, string> kv) => IsKillModifier(kv.Key)).ToDictionary((KeyValuePair<string, string> kv) => kv.Key, (KeyValuePair<string, string> kv) => kv.Value, StringComparer.OrdinalIgnoreCase);
	}

	public static Dictionary<string, string> VanillaBlocks()
	{
		return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			["hud_def_desat_cold_kill"] = "<modifier name=\"hud_def_desat_cold_kill\" numMods=\"30\" userFlags=\"0\">\r\n    <postfx_correct_col_r>1.000 0.000</postfx_correct_col_r>\r\n    <postfx_correct_col_g>1.000 0.000</postfx_correct_col_g>\r\n    <postfx_correct_col_b>1.000 0.000</postfx_correct_col_b>\r\n    <postfx_correct_cutoff>0.000 0.000</postfx_correct_cutoff>\r\n    <postfx_shift_col_r>0.220 1.000</postfx_shift_col_r>\r\n    <postfx_shift_col_g>0.667 1.000</postfx_shift_col_g>\r\n    <postfx_shift_col_b>1.000 1.000</postfx_shift_col_b>\r\n    <postfx_shift_cutoff>0.150 0.000</postfx_shift_cutoff>\r\n    <postfx_desaturation>0.500 0.000</postfx_desaturation>\r\n    <postfx_tonemap_filmic_override_dark>1.000 0.000</postfx_tonemap_filmic_override_dark>\r\n    <postfx_tonemap_filmic_exposure_dark>1.000 0.000</postfx_tonemap_filmic_exposure_dark>\r\n    <postfx_tonemap_filmic_a>1.000 0.000</postfx_tonemap_filmic_a>\r\n    <postfx_tonemap_filmic_b>0.235 0.000</postfx_tonemap_filmic_b>\r\n    <postfx_tonemap_filmic_c>0.383 0.000</postfx_tonemap_filmic_c>\r\n    <postfx_tonemap_filmic_d>0.395 0.000</postfx_tonemap_filmic_d>\r\n    <postfx_tonemap_filmic_e>0.010 0.000</postfx_tonemap_filmic_e>\r\n    <postfx_tonemap_filmic_f>0.300 0.000</postfx_tonemap_filmic_f>\r\n    <postfx_tonemap_filmic_w>4.000 0.000</postfx_tonemap_filmic_w>\r\n    <postfx_tonemap_filmic_override_bright>1.000 0.000</postfx_tonemap_filmic_override_bright>\r\n    <postfx_tonemap_filmic_exposure_bright>-2.000 0.000</postfx_tonemap_filmic_exposure_bright>\r\n    <postfx_tonemap_filmic_a_bright>0.572 0.000</postfx_tonemap_filmic_a_bright>\r\n    <postfx_tonemap_filmic_b_bright>0.300 0.000</postfx_tonemap_filmic_b_bright>\r\n    <postfx_tonemap_filmic_c_bright>0.103 0.000</postfx_tonemap_filmic_c_bright>\r\n    <postfx_tonemap_filmic_d_bright>0.225 0.000</postfx_tonemap_filmic_d_bright>\r\n    <postfx_tonemap_filmic_e_bright>0.010 0.000</postfx_tonemap_filmic_e_bright>\r\n    <postfx_tonemap_filmic_f_bright>0.300 0.000</postfx_tonemap_filmic_f_bright>\r\n    <postfx_tonemap_filmic_w_bright>4.000 0.000</postfx_tonemap_filmic_w_bright>\r\n    <lens_artefacts_intensity>1.000 0.000</lens_artefacts_intensity>\r\n    <lens_artefacts_min_exp_intensity>2.000 0.000</lens_artefacts_min_exp_intensity>\r\n    <lens_artefacts_max_exp_intensity>1.000 0.000</lens_artefacts_max_exp_intensity>\r\n  </modifier>",
			["hud_def_lensdistortion_subtle"] = "<modifier name=\"hud_def_lensdistortion_subtle\" numMods=\"2\" userFlags=\"0\">\r\n    <lens_dist_coeff>-0.100 0.000</lens_dist_coeff>\r\n    <chrom_aberration_coeff>-0.050 0.000</chrom_aberration_coeff>\r\n  </modifier>"
		};
	}

	public static Dictionary<string, string> EmptyBlocks()
	{
		return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			["hud_def_desat_cold_kill"] = KillFxComposer.Block("hud_def_desat_cold_kill", Array.Empty<(string, double, double)>()),
			["hud_def_lensdistortion_subtle"] = KillFxComposer.Block("hud_def_lensdistortion_subtle", Array.Empty<(string, double, double)>())
		};
	}
}
