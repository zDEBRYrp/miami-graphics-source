using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxMuzzleDesire
{
	public sealed class Result
	{
		public Dictionary<string, string> Tokens { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

		public List<FxMuzzleOrder> Orders { get; } = new List<FxMuzzleOrder>();

		public List<string> Missing { get; } = new List<string>();
	}

	public const string Prefix = "mg_muz_";

	public const string DefaultSmoke = "muz_smoking_barrel";

	public static bool IsMuzzleEntry(string name)
	{
		return name.StartsWith("mg_muz_", StringComparison.OrdinalIgnoreCase);
	}

	public static string CloneName(string donor, string kind, string? colour, double count, double speed, double size)
	{
		string key = new FxMuzzleOrder("", donor, kind, colour, count, speed, size).Key;
		string text = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant().Substring(0, 6);
		return "mg_muz_" + text + "_" + donor.ToLowerInvariant();
	}

	public static string SourceOf(string name)
	{
		if (!IsMuzzleEntry(name) || name.Length <= "mg_muz_".Length + 7 || name["mg_muz_".Length + 6] != '_')
		{
			return name;
		}
		return name.Substring("mg_muz_".Length + 7);
	}

	public static Result ForSuppressor(FxMuzzleFlash fl, FxMuzzleMetas.Entry e, Func<string, bool> has)
	{
		Result result = new Result();
		string text = e.Token("FlashFx");
		if (text == null || fl.Mode == "game")
		{
			return result;
		}
		string text2 = null;
		if (fl.Mode == "off")
		{
			text2 = "";
		}
		else if (fl.Shape != null && !has(fl.Shape))
		{
			result.Missing.Add("shape:" + fl.Shape);
		}
		else
		{
			string text3 = fl.Shape ?? SourceOf(e.Text("FlashFx") ?? "");
			bool flag = fl.Colour != null || Math.Abs(fl.Count - 1.0) > 1E-09 || Math.Abs(fl.Speed - 1.0) > 1E-09 || Math.Abs(fl.Size - 1.0) > 1E-09;
			if (text3.Length == 0)
			{
				return result;
			}
			if (!flag)
			{
				text2 = text3;
			}
			else if (!has(text3))
			{
				result.Missing.Add("donor:FlashFx:" + text3.ToLowerInvariant());
			}
			else
			{
				string text4 = CloneName(text3.ToLowerInvariant(), "flash", fl.Colour, fl.Count, fl.Speed, fl.Size);
				result.Orders.Add(new FxMuzzleOrder(text4, text3.ToLowerInvariant(), "flash", fl.Colour, fl.Count, fl.Speed, fl.Size));
				text2 = text4;
			}
		}
		if (text2 != null)
		{
			string text5 = FxMuzzleMetas.TextToken("FlashFx", text2);
			if (text5 != text)
			{
				result.Tokens["FlashFx"] = text5;
			}
		}
		return result;
	}

	public static Result For(FxMuzzleLook? look, FxMuzzleMetas.Entry e, Func<string, bool> has)
	{
		Result r = new Result();
		if (look == null)
		{
			string[] array = new string[6] { "FlashFx", "FlashFxAlt", "FlashFxFP", "FlashFxFPAlt", "MuzzleSmokeFx", "MuzzleSmokeFxFP" };
			foreach (string text in array)
			{
				string text2 = e.Text(text);
				if (text2 != null && text2.Length > 0)
				{
					Text(text, "");
				}
			}
			if (e.Bool("FlashFxLightEnabled") == true)
			{
				string text3 = e.Token("FlashFxLightEnabled");
				if (text3 != null)
				{
					r.Tokens["FlashFxLightEnabled"] = FxMuzzleMetas.ValueToken(text3, "false");
				}
			}
			return r;
		}
		FlashView(look.Flash, "FlashFx", "FlashFxAlt", fp: false, 1.0);
		if (look.Flash.Mode == "own" && Math.Abs(look.Flash.Size - 1.0) > 1E-09)
		{
			double? num = e.Value("FlashFxScale");
			if (num.HasValue)
			{
				double valueOrDefault = num.GetValueOrDefault();
				r.Tokens["FlashFxScale"] = FxMuzzleMetas.ValueToken(e.Token("FlashFxScale"), FxMuzzleMetas.F6(valueOrDefault * look.Flash.Size));
			}
		}
		SmokeView(look.Smoke, "MuzzleSmokeFx");
		if (look.Smoke.Mode == "own" && Math.Abs(look.Smoke.Inc - 1.0) > 1E-09)
		{
			double? num = e.Value("MuzzleSmokeFxIncPerShot");
			if (num.HasValue)
			{
				double valueOrDefault2 = num.GetValueOrDefault();
				r.Tokens["MuzzleSmokeFxIncPerShot"] = FxMuzzleMetas.ValueToken(e.Token("MuzzleSmokeFxIncPerShot"), FxMuzzleMetas.F6(Math.Clamp(valueOrDefault2 * look.Smoke.Inc, 0.0, 1.0)));
			}
		}
		ShellView(look.Shell, "ShellFx", fp: false);
		if (look.Fp != "game")
		{
			FxMuzzleView fxMuzzleView = ((look.Fp == "own" && look.FpView != null) ? look.FpView : new FxMuzzleView
			{
				Flash = look.Flash,
				Smoke = look.Smoke,
				Shell = look.Shell
			});
			double num2 = ((look.Flash.Mode == "own") ? look.Flash.Size : 1.0);
			double value = ((look.Fp == "own" && fxMuzzleView.Flash.Mode == "own") ? (fxMuzzleView.Flash.Size / num2) : 1.0);
			FlashView(fxMuzzleView.Flash, "FlashFxFP", "FlashFxFPAlt", fp: true, Math.Round(value, 4));
			SmokeView(fxMuzzleView.Smoke, "MuzzleSmokeFxFP");
			ShellView(fxMuzzleView.Shell, "ShellFxFP", fp: true);
		}
		FxMuzzleLight li = look.Light;
		if (li.Mode == "off")
		{
			if (e.Bool("FlashFxLightEnabled") == true)
			{
				r.Tokens["FlashFxLightEnabled"] = FxMuzzleMetas.ValueToken(e.Token("FlashFxLightEnabled"), "false");
			}
		}
		else if (li.Mode == "own")
		{
			if (e.Bool("FlashFxLightEnabled") == false)
			{
				r.Tokens["FlashFxLightEnabled"] = FxMuzzleMetas.ValueToken(e.Token("FlashFxLightEnabled"), "true");
			}
			string text4 = li.Colour ?? ((look.Flash.Mode == "own") ? look.Flash.Colour : null);
			if (text4 != null)
			{
				double[] array2 = e.Vec("FlashFxLightRGBAMin");
				if (array2 != null)
				{
					double[] array3 = e.Vec("FlashFxLightRGBAMax");
					if (array3 != null)
					{
						(double R, double G, double B) tuple = FxDoc.Rgb(text4);
						double item = tuple.R;
						double item2 = tuple.G;
						double item3 = tuple.B;
						double k = ((lum(array3) > 1E-06) ? Math.Clamp(lum(array2) / lum(array3), 0.0, 1.0) : 1.0);
						double[] array4 = new double[3]
						{
							Math.Round(item * 255.0),
							Math.Round(item2 * 255.0),
							Math.Round(item3 * 255.0)
						};
						r.Tokens["FlashFxLightRGBAMax"] = FxMuzzleMetas.VecToken(e.Token("FlashFxLightRGBAMax"), array4);
						r.Tokens["FlashFxLightRGBAMin"] = FxMuzzleMetas.VecToken(e.Token("FlashFxLightRGBAMin"), array4.Select((double c) => Math.Round(c * k)).ToArray());
					}
				}
			}
			if (Math.Abs(li.Intensity - 1.0) > 1E-09)
			{
				double[] array5 = e.Vec("FlashFxLightIntensityMinMax");
				if (array5 != null)
				{
					r.Tokens["FlashFxLightIntensityMinMax"] = FxMuzzleMetas.VecToken(e.Token("FlashFxLightIntensityMinMax"), array5.Select((double x) => x * li.Intensity).ToArray());
				}
			}
			if (Math.Abs(li.Range - 1.0) > 1E-09)
			{
				double[] array6 = e.Vec("FlashFxLightRangeMinMax");
				if (array6 != null)
				{
					r.Tokens["FlashFxLightRangeMinMax"] = FxMuzzleMetas.VecToken(e.Token("FlashFxLightRangeMinMax"), array6.Select((double x) => x * li.Range).ToArray());
				}
			}
		}
		foreach (string item4 in r.Tokens.Keys.ToList())
		{
			if (e.Token(item4) == r.Tokens[item4])
			{
				r.Tokens.Remove(item4);
			}
		}
		return r;
		string Cur(string f)
		{
			return SourceOf(e.Text(f) ?? "");
		}
		void FlashView(FxMuzzleFlash fl, string main, string alt, bool fp, double sizeK)
		{
			if (!(fl.Mode == "game"))
			{
				if (fl.Mode == "off")
				{
					string text5 = e.Text(main);
					if (text5 != null && text5.Length > 0)
					{
						Text(main, "");
					}
					text5 = e.Text(alt);
					if (text5 != null && text5.Length > 0)
					{
						Text(alt, "");
					}
				}
				else if (fl.Shape != null && !has(fl.Shape))
				{
					r.Missing.Add("shape:" + fl.Shape);
				}
				else
				{
					string text6;
					if (fl.Shape == null)
					{
						text6 = null;
					}
					else
					{
						text6 = (fp ? FpShape(fl.Shape) : fl.Shape);
					}
					string text7 = text6 ?? Cur(main);
					if (text7.Length > 0 && e.Token(main) != null)
					{
						string text8 = Tuned(main, text7, "flash", fl.Colour, fl.Count, fl.Speed, sizeK);
						if (text8 != null)
						{
							Text(main, text8);
						}
					}
					string text5 = e.Text(alt);
					if (text5 != null && text5.Length > 0)
					{
						if (look.Alt == "off")
						{
							Text(alt, "");
						}
						else if (!(look.Alt != "look"))
						{
							string donor = text6 ?? Cur(alt);
							string text9 = Tuned(alt, donor, "flash", fl.Colour, fl.Count, fl.Speed, sizeK);
							if (text9 != null)
							{
								Text(alt, text9);
							}
						}
					}
				}
			}
		}
		string FpShape(string shape)
		{
			if (!has(shape + "_fp"))
			{
				return shape;
			}
			return shape + "_fp";
		}
		void ShellView(string? shell, string field, bool fp)
		{
			if (shell != null && e.Token(field) != null)
			{
				if (shell == "none")
				{
					string text5 = e.Text(field);
					if (text5 != null && text5.Length > 0)
					{
						Text(field, "");
					}
				}
				else if (!has(shell))
				{
					r.Missing.Add("shape:" + shell);
				}
				else
				{
					Text(field, (fp && has(shell + "_fp")) ? (shell + "_fp") : shell);
				}
			}
		}
		void SmokeView(FxMuzzleSmoke sm, string field)
		{
			if (!(sm.Mode == "game") && e.Token(field) != null)
			{
				if (sm.Mode == "off")
				{
					string text5 = e.Text(field);
					if (text5 != null && text5.Length > 0)
					{
						Text(field, "");
					}
				}
				else
				{
					string text6 = Cur(field);
					if (text6.Length == 0)
					{
						if (!has("muz_smoking_barrel"))
						{
							r.Missing.Add("shape:muz_smoking_barrel");
							return;
						}
						text6 = "muz_smoking_barrel";
					}
					string text7 = Tuned(field, text6, "smoke", sm.Colour, sm.Count, sm.Speed, 1.0);
					if (text7 != null)
					{
						Text(field, text7);
					}
				}
			}
		}
		void Text(string f, string v)
		{
			string text5 = e.Token(f);
			if (text5 != null && text5 != (v = FxMuzzleMetas.TextToken(f, v)))
			{
				r.Tokens[f] = v;
			}
		}
		string? Tuned(string field, string donor, string kind, string? colour, double count, double speed, double size)
		{
			if (colour == null && !(Math.Abs(count - 1.0) > 1E-09) && !(Math.Abs(speed - 1.0) > 1E-09) && !(Math.Abs(size - 1.0) > 1E-09))
			{
				return donor;
			}
			donor = donor.ToLowerInvariant();
			if (!has(donor))
			{
				r.Missing.Add("donor:" + field + ":" + donor);
				return null;
			}
			string name = CloneName(donor, kind, colour, count, speed, size);
			if (name.Length > 60)
			{
				r.Missing.Add("name:" + donor);
				return null;
			}
			if (!r.Orders.Any((FxMuzzleOrder o) => o.Name == name))
			{
				r.Orders.Add(new FxMuzzleOrder(name, donor, kind, colour, count, speed, size));
			}
			return name;
		}
		static double lum(double[] c)
		{
			return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];
		}
	}
}
