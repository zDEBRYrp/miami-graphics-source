using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MiamiGraphics.Core.Services.KillFx;

public static class KillFxComposer
{
	public static Dictionary<string, string> Build(KillFxSpec spec)
	{
		double s = Clamp01(spec.Strength);
		List<(string, double, double)> list = new List<(string, double, double)>();
		switch (spec.Look)
		{
		case "grad_bottom":
			list.Add(("postfx_grad_bottom_col_r", Toward(1.0, spec.R), 0.0));
			list.Add(("postfx_grad_bottom_col_g", Toward(1.0, spec.G), 0.0));
			list.Add(("postfx_grad_bottom_col_b", Toward(1.0, spec.B), 0.0));
			list.Add(("postfx_grad_middle_bottom_midpoint", Math.Clamp(spec.Reach, 0.05, 1.0), 0.0));
			break;
		case "full":
			AddFullScreen(list, spec, Toward);
			break;
		case "shift":
			list.Add(("postfx_shift_col_r", Toward(1.0, spec.R), 1.0));
			list.Add(("postfx_shift_col_g", Toward(1.0, spec.G), 1.0));
			list.Add(("postfx_shift_col_b", Toward(1.0, spec.B), 1.0));
			list.Add(("postfx_shift_cutoff", Math.Clamp(spec.Reach, 0.0, 1.0), 0.0));
			break;
		default:
			list.Add(("postfx_grad_top_col_r", Toward(1.0, spec.R), 0.0));
			list.Add(("postfx_grad_top_col_g", Toward(1.0, spec.G), 0.0));
			list.Add(("postfx_grad_top_col_b", Toward(1.0, spec.B), 0.0));
			list.Add(("postfx_grad_top_middle_midpoint", Math.Clamp(spec.Reach, 0.05, 1.0), 0.0));
			break;
		case "mono":
			break;
		}
		double num = ((spec.Look == "mono") ? 1.0 : Clamp01(spec.Desaturation));
		if (num > 0.0)
		{
			list.Add(("postfx_desaturation", 1.0 - num * s, 0.0));
		}
		double num2 = Clamp01(spec.Vignette);
		if (num2 > 0.0)
		{
			list.Add(("postfx_vignetting_intensity", Toward(0.0, num2), 0.0));
			list.Add(("postfx_vignetting_radius", 1.0, 0.0));
		}
		string lens = spec.Lens;
		string text;
		if (lens == "vanilla")
		{
			text = "<modifier name=\"hud_def_lensdistortion_subtle\" numMods=\"2\" userFlags=\"0\">\r\n    <lens_dist_coeff>-0.100 0.000</lens_dist_coeff>\r\n    <chrom_aberration_coeff>-0.050 0.000</chrom_aberration_coeff>\r\n  </modifier>";
		}
		else
		{
			text = ((!(lens == "strong")) ? Block("hud_def_lensdistortion_subtle", Array.Empty<(string, double, double)>()) : Block("hud_def_lensdistortion_subtle", new (string, double, double)[2]
			{
				("lens_dist_coeff", -0.2, 0.0),
				("chrom_aberration_coeff", -0.05, 0.0)
			}));
		}
		string value = text;
		return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			["hud_def_desat_cold_kill"] = Block("hud_def_desat_cold_kill", list),
			["hud_def_lensdistortion_subtle"] = value
		};
		double Toward(double neutral, double v)
		{
			return neutral + (Clamp01(v) - neutral) * s;
		}
	}

	public static void AddFullScreen(List<(string, double, double)> vars, KillFxSpec spec, Func<double, double, double> toward)
	{
		string[] array = new string[3] { "top", "middle", "bottom" };
		foreach (string text in array)
		{
			vars.Add(("postfx_grad_" + text + "_col_r", toward(1.0, spec.R), 0.0));
			vars.Add(("postfx_grad_" + text + "_col_g", toward(1.0, spec.G), 0.0));
			vars.Add(("postfx_grad_" + text + "_col_b", toward(1.0, spec.B), 0.0));
		}
	}

	public static string Block(string name, IReadOnlyList<(string Var, double A, double B)> vars)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("<modifier name=\"").Append(name).Append("\" numMods=\"")
			.Append(vars.Count.ToString(CultureInfo.InvariantCulture))
			.Append("\" userFlags=\"0\">\n");
		foreach (var (value, v, v2) in vars)
		{
			stringBuilder.Append("    <").Append(value).Append('>')
				.Append(Num(v))
				.Append(' ')
				.Append(Num(v2))
				.Append("</")
				.Append(value)
				.Append(">\n");
		}
		stringBuilder.Append("  </modifier>");
		return stringBuilder.ToString();
	}

	private static string Num(double v)
	{
		return v.ToString("0.0000", CultureInfo.InvariantCulture);
	}

	private static double Clamp01(double v)
	{
		if (!double.IsNaN(v))
		{
			return Math.Clamp(v, 0.0, 1.0);
		}
		return 0.0;
	}
}
