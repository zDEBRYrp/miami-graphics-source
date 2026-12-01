using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.Mapping;

public static class LampRecipeGuard
{
	public sealed record Range(double Min, double Max, double Default);

	public static readonly Range Intensity = new Range(0.0, 4.0, 1.0);

	public static readonly Range RangeMul = new Range(0.2, 4.0, 1.0);

	public static readonly Range Cone = new Range(0.2, 3.0, 1.0);

	public static readonly Range Softness = new Range(0.25, 4.0, 1.0);

	public static readonly Range Beam = new Range(0.0, 4.0, 0.0);

	public static readonly Range BeamWidth = new Range(0.1, 2.0, 0.5);

	public static readonly Range Corona = new Range(0.0, 4.0, 1.0);

	public static readonly Range GlareSize = new Range(0.0, 4.0, 1.0);

	public static readonly Range FxScale = new Range(0.1, 4.0, 1.0);

	public const int MaxModels = 200;

	public const int MaxName = 64;

	private static readonly Regex Hex = new Regex("^#[0-9a-fA-F]{6}$", RegexOptions.CultureInvariant);

	private static readonly Regex ModelName = new Regex("^[a-z0-9_]{1,64}$", RegexOptions.CultureInvariant);

	private static readonly Regex PackName = new Regex("^[A-Za-z0-9_.\\-]{1,64}$", RegexOptions.CultureInvariant);

	public static double Clamp(double v, Range r)
	{
		if (!double.IsFinite(v))
		{
			return r.Default;
		}
		return Math.Clamp(v, r.Min, r.Max);
	}

	public static string? Colour(string? s)
	{
		string text = s?.Trim();
		if (text == null || !Hex.IsMatch(text))
		{
			return null;
		}
		return text.ToLowerInvariant();
	}

	public static LampRecipe Normalize(LampRecipe r)
	{
		r.V = 1;
		r.Color = Colour(r.Color);
		r.Intensity = Clamp(r.Intensity, Intensity);
		r.Range = Clamp(r.Range, RangeMul);
		r.Cone = Clamp(r.Cone, Cone);
		r.Softness = Clamp(r.Softness, Softness);
		r.Beam = Clamp(r.Beam, Beam);
		r.Corona = Clamp(r.Corona, Corona);
		r.FxScale = Clamp(r.FxScale, FxScale);
		double? glareSize = r.GlareSize;
		double? glareSize2;
		if (glareSize.HasValue)
		{
			double valueOrDefault = glareSize.GetValueOrDefault();
			glareSize2 = Clamp(valueOrDefault, GlareSize);
		}
		else
		{
			glareSize2 = null;
		}
		r.GlareSize = glareSize2;
		glareSize = r.BeamWidth;
		double? beamWidth;
		if (glareSize.HasValue)
		{
			double valueOrDefault2 = glareSize.GetValueOrDefault();
			beamWidth = Clamp(valueOrDefault2, BeamWidth);
		}
		else
		{
			beamWidth = null;
		}
		r.BeamWidth = beamWidth;
		if (r.Models != null)
		{
			List<string> list = (from m in r.Models
				where m != null
				select m.Trim().ToLowerInvariant() into m
				where ModelName.IsMatch(m)
				select m).Distinct().Take(200).ToList();
			r.Models = ((list.Count > 0) ? list : null);
		}
		if (r.Groups != null)
		{
			r.Groups = (from g in r.Groups
				where g != null
				select g.Trim().ToLowerInvariant() into g
				where LampFamilies.All.Contains(g)
				select g).Distinct().ToList();
		}
		if (r.GroupColors != null)
		{
			Dictionary<string, string> dictionary = new Dictionary<string, string>();
			foreach (var (text3, s) in r.GroupColors)
			{
				string text4 = text3?.Trim().ToLowerInvariant();
				if (text4 != null && LampFamilies.All.Contains(text4))
				{
					string text5 = Colour(s);
					if (text5 != null)
					{
						dictionary[text4] = text5;
					}
				}
			}
			r.GroupColors = ((dictionary.Count > 0) ? dictionary : null);
		}
		LampHours hours = r.Hours;
		if (hours != null)
		{
			int num = hours.From;
			bool flag = ((num < 0 || num > 23) ? true : false);
			bool flag2 = flag;
			if (!flag2)
			{
				int to = hours.To;
				bool flag3 = ((to < 0 || to > 23) ? true : false);
				flag2 = flag3;
			}
			if (flag2)
			{
				r.Hours = null;
			}
		}
		LampFlicker flicker = r.Flicker;
		if (flicker != null)
		{
			string text6 = flicker.Level?.Trim().ToLowerInvariant();
			string text7 = flicker.Kind?.Trim().ToLowerInvariant();
			if (text6 == null || !LampFamilies.Flicker.ContainsKey(text6))
			{
				r.Flicker = null;
			}
			else
			{
				flicker.Level = text6;
				flicker.Kind = ((text7 == "random") ? "random" : "electric");
			}
		}
		if (r.Fx != null)
		{
			string text8 = r.Fx.Trim();
			int num = text8.Length;
			r.Fx = ((num > 0 && num <= 64 && text8.All((char ch) => char.IsAsciiLetterOrDigit(ch) || ch == '_')) ? text8 : null);
		}
		LampBase lampBase = r.Base;
		if (lampBase != null && !PackName.IsMatch(lampBase.Pack ?? ""))
		{
			r.Base = null;
		}
		LampBase lampBase2 = r.Base;
		if (lampBase2 != null)
		{
			string name = lampBase2.Name;
			if (name != null && name.Length > 120)
			{
				lampBase2.Name = lampBase2.Name.Substring(0, 120);
			}
		}
		LampParticles particles = r.Particles;
		if (particles != null)
		{
			particles.Count = Clamp(particles.Count, new Range(0.1, 4.0, 1.0));
			particles.Size = Clamp(particles.Size, new Range(0.2, 4.0, 1.0));
			particles.Colour = Colour(particles.Colour);
		}
		return r;
	}

	public static (byte r, byte g, byte b) RainbowColour(string model)
	{
		string text = (model ?? "").Trim().ToLowerInvariant();
		string text2;
		if (text.EndsWith(".yft", StringComparison.Ordinal) || text.EndsWith(".ydr", StringComparison.Ordinal))
		{
			text2 = text;
			text = text2.Substring(0, text2.Length - 4);
		}
		uint num = 2166136261u;
		text2 = text;
		foreach (char c in text2)
		{
			num ^= c;
			num *= 16777619;
		}
		return Hsv(num % 360, 0.85, 1.0);
	}

	private static (byte, byte, byte) Hsv(double h, double s, double v)
	{
		double num = v * s;
		double num2 = num * (1.0 - Math.Abs(h / 60.0 % 2.0 - 1.0));
		double num3 = v - num;
		double num5;
		double num6;
		double num7;
		if (!(h < 60.0))
		{
			if (!(h < 120.0))
			{
				if (!(h < 180.0))
				{
					if (!(h < 240.0))
					{
						if (!(h < 300.0))
						{
							double num4 = num2;
							num5 = num4;
							num6 = 0.0;
							num7 = num;
						}
						else
						{
							double num4 = num;
							num5 = num4;
							num6 = 0.0;
							num7 = num2;
						}
					}
					else
					{
						double num4 = num2;
						double num8 = num;
						num5 = num8;
						num6 = num4;
						num7 = 0.0;
					}
				}
				else
				{
					double num8 = num;
					double num4 = num2;
					num5 = num4;
					num6 = num8;
					num7 = 0.0;
				}
			}
			else
			{
				double num4 = num;
				num5 = 0.0;
				num6 = num4;
				num7 = num2;
			}
		}
		else
		{
			double num4 = num2;
			num5 = 0.0;
			num6 = num4;
			num7 = num;
		}
		return (B(num7 + num3), B(num6 + num3), B(num5 + num3));
		static byte B(double t)
		{
			return (byte)Math.Clamp(Math.Round(t * 255.0), 0.0, 255.0);
		}
	}
}
