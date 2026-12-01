using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MiamiGraphics.Core.Services;

public static class MinimapBarFxService
{
	private enum Kind
	{
		Static,
		Scroll,
		Pulse,
		Rise,
		Steps
	}

	private enum Mode
	{
		Map,
		Rgb,
		Light
	}

	private sealed record Layer(string Pat, Kind Kind, double Period, double Span, double Cycle, Mode Mode, double Alpha = 1.0, string? Pulse = null, string? Steps = null);

	private sealed record Style(string Id, Layer[] Layers, (double R0, double R1)? Rate = null, string? DefFrom = null, string? DefTo = null);

	private readonly record struct Frame(double Dx, double Dy, double B, int Ar, int Ag, int Ab);

	private readonly record struct BarSlot(SwfMatrix M, double Aspect);

	public const string HpFillName = "mgHpFill";

	public const string ArFillName = "mgArFill";

	public const string HitName = "mgHit";

	public const int Fps = 30;

	public const int RateFrames = 30;

	private const int Tw = 200;

	private const int TileH = 16;

	private const int MaxBitmapW = 4096;

	private static readonly Dictionary<string, Style> Catalog = new Style[31]
	{
		new Style("gradient", new Layer[1] { L("gradient", Kind.Static, 0.0, 0.0, Mode.Map, 1.0) }),
		new Style("shimmer", new Layer[1] { L("shimmer", Kind.Scroll, 8.0, 2.2) }),
		new Style("glint", new Layer[1] { L("glint", Kind.Scroll, 0.0, 3.0, Mode.Map, 2.0) }),
		new Style("flow", new Layer[1] { L("flow", Kind.Scroll, 4.0, 1.6) }),
		new Style("wave", new Layer[1] { L("wave", Kind.Scroll, 5.0, 2.0) }),
		new Style("stripes", new Layer[1] { L("stripes", Kind.Scroll, 1.6, 0.9) }),
		new Style("chevron", new Layer[1] { L("chevron", Kind.Scroll, 1.6, 0.9) }),
		new Style("charge", new Layer[1] { L("charge", Kind.Scroll, 3.0, 1.0) }),
		new Style("plasma", new Layer[1] { L("plasma", Kind.Scroll, 6.0, 3.0) }),
		new Style("lava", new Layer[1] { L("lava", Kind.Scroll, 7.0, 5.0) }),
		new Style("fire", new Layer[1] { L("fire", Kind.Scroll, 3.0, 1.1) }),
		new Style("electric", new Layer[1] { L("electric", Kind.Scroll, 4.0, 0.45) }),
		new Style("matrix", new Layer[1] { L("matrix", Kind.Scroll, 4.0, 1.4) }),
		new Style("glitter", new Layer[1] { L("glitter", Kind.Scroll, 6.0, 2.4) }),
		new Style("hologram", new Layer[1] { L("hologram", Kind.Scroll, 2.0, 1.0) }),
		new Style("rainbow", new Layer[1] { L("rainbow", Kind.Scroll, 0.0, 3.0, Mode.Rgb, 1.0) }),
		new Style("aurora", new Layer[1] { L("aurora", Kind.Scroll, 10.0, 5.0, Mode.Rgb) }),
		new Style("pulse", new Layer[1] { L("bulge", Kind.Pulse, 1.0, 1.2, Mode.Map, 0.0, 1.0, "pulse") }),
		new Style("breath", new Layer[1] { L("bulge", Kind.Pulse, 1.0, 3.6, Mode.Map, 0.0, 1.0, "breath") }),
		new Style("heartbeat", new Layer[1] { L("bulge", Kind.Pulse, 1.0, 1.1, Mode.Map, 0.0, 1.0, "heart") }),
		new Style("neon", new Layer[1] { L("neon", Kind.Pulse, 1.0, 2.4, Mode.Map, 0.0, 1.0, "neon") }),
		new Style("alarm", new Layer[1] { L("bulge", Kind.Pulse, 1.0, 1.0, Mode.Map, 0.0, 1.0, "alarm") }, (0.6, 3.2)),
		new Style("ecg", new Layer[1] { L("ecg", Kind.Scroll, 10.0, 1.0) }, (1.0, 2.4)),
		new Style("carbon", new Layer[2]
		{
			L("carbon", Kind.Static, 2.0, 0.0),
			L("sheen", Kind.Scroll, 0.0, 5.0, Mode.Light, 3.0, 0.35)
		}),
		new Style("ice", new Layer[2]
		{
			L("ice", Kind.Static, 3.0, 0.0),
			L("glintL", Kind.Scroll, 0.0, 4.0, Mode.Light, 2.5, 0.7)
		}, null, "#0B3A5A", "#E6FBFF"),
		new Style("gold", new Layer[2]
		{
			L("metal", Kind.Static, 4.0, 0.0),
			L("glintL", Kind.Scroll, 0.0, 3.0, Mode.Light, 2.0, 0.8)
		}, null, "#5A3A06", "#FFF1B8"),
		new Style("toxic", new Layer[1] { L("bubbles", Kind.Rise, 3.0, 2.2) }, null, "#16300A", "#B8FF3C"),
		new Style("glitch", new Layer[1] { L("scan", Kind.Steps, 3.0, 2.0, Mode.Map, 0.0, 1.0, null, "glitch") }),
		new Style("segments", new Layer[1] { L("segments", Kind.Static, 0.0, 0.0, Mode.Map, 0.1) }),
		new Style("police", new Layer[1] { L("police", Kind.Steps, 0.0, 0.6, Mode.Rgb, 1.0, 1.0, null, "police") }),
		new Style("cosmos", new Layer[2]
		{
			L("nebula", Kind.Scroll, 0.0, 9.0, Mode.Rgb, 2.0),
			L("stars", Kind.Pulse, 4.0, 1.4, Mode.Light, 0.0, 1.0, "twinkle")
		})
	}.ToDictionary((Style s) => s.Id, StringComparer.Ordinal);

	private const double Tau = Math.PI * 2.0;

	private static readonly (double Dx, double B)[] PoliceSteps = new (double, double)[6]
	{
		(0.0, 1.0),
		(0.0, 0.2),
		(0.0, 1.0),
		(0.0, 0.2),
		(0.5, 1.0),
		(0.5, 0.2)
	};

	private static readonly int[] Identity = new int[8] { 256, 256, 256, 256, 0, 0, 0, 0 };

	private const double ArmourStretch = 2.049;

	private static Layer L(string pat, Kind k, double period, double cycle, Mode m = Mode.Map, double span = 0.0, double alpha = 1.0, string? pulse = null, string? steps = null)
	{
		return new Layer(pat, k, period, span, cycle, m, alpha, pulse, steps);
	}

	public static bool IsKnown(string? id)
	{
		if (id != null)
		{
			return Catalog.ContainsKey(id);
		}
		return false;
	}

	public static (double R0, double R1)? RateOf(string? id)
	{
		if (id == null || !Catalog.TryGetValue(id, out Style value))
		{
			return null;
		}
		return value.Rate;
	}

	public static MinimapBarFxSpec? HpSpec(MinimapTweaks? t)
	{
		if ((object)t == null || !IsKnown(t.BarHpFx))
		{
			return null;
		}
		return new MinimapBarFxSpec(t.BarHpFx, t.BarHpFxFrom, t.BarHpFxTo, t.BarHpFxSpeed ?? 1.0, t.BarHpFxPower ?? 100.0);
	}

	public static MinimapBarFxSpec? ArSpec(MinimapTweaks? t)
	{
		if ((object)t == null || !IsKnown(t.BarArFx))
		{
			return null;
		}
		return new MinimapBarFxSpec(t.BarArFx, t.BarArFxFrom, t.BarArFxTo, t.BarArFxSpeed ?? 1.0, t.BarArFxPower ?? 100.0);
	}

	public static bool Requested(MinimapTweaks? t)
	{
		if ((object)HpSpec(t) == null)
		{
			return (object)ArSpec(t) != null;
		}
		return true;
	}

	private static double Frac(double x)
	{
		return x - Math.Floor(x);
	}

	private static double Clamp01(double x)
	{
		if (!(x < 0.0))
		{
			if (!(x > 1.0))
			{
				return x;
			}
			return 1.0;
		}
		return 0.0;
	}

	private static double Gauss(double x, double c, double w)
	{
		double num = (x - c) / w;
		return Math.Exp((0.0 - num) * num);
	}

	private static double Smooth(double e0, double e1, double x)
	{
		double num = Clamp01((x - e0) / (e1 - e0));
		return num * num * (3.0 - 2.0 * num);
	}

	private static double Tri(double x)
	{
		return 1.0 - 4.0 * Math.Abs(Frac(x) - 0.5);
	}

	internal static double Hash(int x, int y)
	{
		int num = x * 374761393 + y * 668265263;
		int num2 = (num ^ (num >>> 13)) * 1274126177;
		return (double)(uint)(num2 ^ (num2 >>> 16)) / 4294967296.0;
	}

	private static (double R, double G, double B) Hsl(double h, double s, double l)
	{
		h = Frac(h);
		double num = ((l < 0.5) ? (l * (1.0 + s)) : (l + s - l * s));
		double p = 2.0 * l - num;
		return (R: Hue(p, num, h + 1.0 / 3.0), G: Hue(p, num, h), B: Hue(p, num, h - 1.0 / 3.0));
		static double Hue(double num2, double q, double t)
		{
			if (t < 0.0)
			{
				t++;
			}
			if (t > 1.0)
			{
				t--;
			}
			if (t < 1.0 / 6.0)
			{
				return num2 + (q - num2) * 6.0 * t;
			}
			if (t < 0.5)
			{
				return q;
			}
			if (t < 2.0 / 3.0)
			{
				return num2 + (q - num2) * (2.0 / 3.0 - t) * 6.0;
			}
			return num2;
		}
	}

	private static double EcgY(double u)
	{
		u = Frac(u);
		double result = 0.62 - 0.07 * Gauss(u, 0.16, 0.03) - 0.1 * Gauss(u, 0.6, 0.05);
		if (u >= 0.3 && u < 0.33)
		{
			result = 0.62 + 0.22999999999999998 * (u - 0.3) / 0.03;
		}
		else if (u >= 0.33 && u < 0.36)
		{
			result = 0.85 + -0.75 * (u - 0.33) / 0.03;
		}
		else if (u >= 0.36 && u < 0.38)
		{
			result = 0.1 + 0.65 * (u - 0.36) / 0.02;
		}
		else if (u >= 0.38 && u < 0.41)
		{
			result = 0.75 + -0.13 * (u - 0.38) / 0.03;
		}
		return result;
	}

	private static (double R, double G, double B, double A) Sample(string pat, double u, double v, double p)
	{
		double num;
		switch (pat)
		{
		case "gradient":
			num = 0.12 + 0.88 * u;
			break;
		case "shimmer":
			num = 0.42 + 0.58 * Gauss(Frac(u - 0.12 * v / Math.Max(1.0, p)), 0.5, 0.16);
			break;
		case "glint":
			num = 0.38 + 0.62 * Gauss(Frac(u - 0.006 * v), 0.5, 0.03);
			break;
		case "flow":
			num = 0.5 + 0.5 * Math.Sin(Math.PI * 2.0 * (u + 0.25 * v));
			break;
		case "wave":
		{
			double num15 = 0.5 + 0.3 * Math.Sin(Math.PI * 2.0 * u);
			num = 0.22 + 0.78 * Smooth(0.24, 0.04, Math.Abs(v - num15));
			break;
		}
		case "stripes":
			num = ((Frac(u + 0.5 * v) < 0.5) ? 1.0 : 0.32);
			break;
		case "chevron":
			num = ((Frac(u + 0.55 * Math.Abs(v - 0.5)) < 0.5) ? 1.0 : 0.32);
			break;
		case "charge":
			num = 0.15 + 0.85 * Math.Pow(u, 2.2);
			break;
		case "plasma":
		{
			double num8 = Math.Sin(Math.PI * 2.0 * u) + 0.6 * Math.Sin(Math.PI * 2.0 * (2.0 * u + v)) + 0.4 * Math.Sin(Math.PI * 2.0 * (3.0 * u - v) + 1.7);
			num = Clamp01(0.5 + 0.5 * num8 / 2.0);
			break;
		}
		case "lava":
		{
			double num10 = Math.Sin(Math.PI * 2.0 * (u + 0.12 * Math.Sin(Math.PI * 2.0 * (2.0 * u + 0.5 * v))));
			num = Clamp01(Math.Pow(0.5 + 0.5 * num10, 1.6) * 0.85 + 0.15 * (1.0 - v));
			break;
		}
		case "fire":
		{
			double num9 = 0.5 + 0.22 * Math.Sin(Math.PI * 2.0 * u) + 0.14 * Math.Sin(Math.PI * 2.0 * (3.0 * u + 0.3));
			num = Clamp01(0.18 + 0.7 * Smooth(num9 + 0.05, num9 - 0.25, 1.0 - v) + 0.12 * v);
			break;
		}
		case "electric":
		{
			double c = 0.5 + 0.28 * Tri(3.0 * u) + 0.08 * Tri(11.0 * u);
			num = 0.1 + 0.9 * Gauss(v, c, 0.08);
			break;
		}
		case "matrix":
		{
			int num25 = (int)Math.Floor(u * 8.0);
			int num26 = (int)Math.Floor(v * 3.0);
			num = ((Hash(num25, num26) > 0.5) ? (0.35 + 0.65 * Hash(num25 + 31, num26 + 17)) : 0.06);
			if (Frac(u * 8.0) > 0.82 || Frac(v * 3.0) > 0.85)
			{
				num *= 0.4;
			}
			break;
		}
		case "glitter":
		{
			int num16 = (int)Math.Floor(u * 24.0);
			int num17 = (int)Math.Floor(v * 5.0);
			double num18 = 0.22 + 0.12 * Hash(num16 + 3, num17 + 9);
			double num19 = Math.Max(Math.Abs(Frac(u * 24.0) - 0.5), Math.Abs(Frac(v * 5.0) - 0.5)) * 2.0;
			num = ((Hash(num16 + 101, num17 + 7) > 0.82) ? Math.Max(num18, 1.0 - num19 * num19) : num18);
			break;
		}
		case "hologram":
		{
			double num7 = ((Frac(4.0 * u) < 0.5) ? 1.0 : 0.55);
			num = 0.15 + 0.85 * num7 * (0.75 + 0.25 * Math.Sin(Math.PI * 6.0 * v));
			break;
		}
		case "rainbow":
		{
			(double, double, double) tuple2 = Hsl(u, 0.95, 0.56);
			return (R: tuple2.Item1, G: tuple2.Item2, B: tuple2.Item3, A: 1.0);
		}
		case "aurora":
		{
			double h2 = 0.4 + 0.1 * Math.Sin(Math.PI * 2.0 * u) + 0.05 * Math.Sin(Math.PI * 2.0 * (2.0 * u + v));
			double x2 = 0.3 + 0.28 * (1.0 - v) + 0.08 * Math.Sin(Math.PI * 4.0 * u);
			(double, double, double) tuple3 = Hsl(h2, 0.85, Clamp01(x2));
			return (R: tuple3.Item1, G: tuple3.Item2, B: tuple3.Item3, A: 1.0);
		}
		case "bulge":
			num = 0.72 + 0.28 * Math.Sin(Math.PI * v);
			break;
		case "neon":
			num = 0.55 + 0.45 * Math.Sin(Math.PI * v);
			break;
		case "ecg":
		{
			double num5 = 9.0;
			for (int i = -8; i <= 8; i++)
			{
				num5 = Math.Min(num5, Math.Abs(v - EcgY(u + (double)i * 0.001)));
			}
			num = 0.15 + 0.85 * Math.Exp((0.0 - num5 / 0.07) * (num5 / 0.07));
			break;
		}
		case "carbon":
		{
			int num27 = (int)Math.Floor(u * 8.0);
			int num28 = (int)Math.Floor(v * 2.0);
			num = (((num27 + num28) % 4 < 2) ? (0.55 + 0.25 * Math.Sin(Math.PI * Frac(u * 8.0))) : (0.32 + 0.18 * Math.Sin(Math.PI * Frac(v * 2.0))));
			break;
		}
		case "sheen":
			return (R: 1.0, G: 1.0, B: 1.0, A: Gauss(u, 0.5, 0.12));
		case "glintL":
			return (R: 1.0, G: 1.0, B: 1.0, A: Gauss(Frac(u - 0.004 * v), 0.5, 0.035));
		case "ice":
		{
			int num20 = (int)Math.Floor(v * 2.0);
			double num21 = (double)(num20 % 2) * 0.5;
			double num22 = Frac(u * 6.0 + num21);
			int num23 = (int)Math.Floor(u * 6.0 + num21) % 6;
			double val = Math.Min(num22, 1.0 - num22) * (p / 6.0);
			double val2 = Math.Min(Frac(v * 2.0), 1.0 - Frac(v * 2.0)) * 0.5;
			double num24 = 0.5 + 0.22 * Hash(num23 + 5, num20 + 11) + 0.15 * (1.0 - v);
			num = ((Math.Min(val, val2) < 0.04) ? 1.0 : num24);
			break;
		}
		case "metal":
			num = Clamp01(((v < 0.35) ? (0.95 + -0.19999999999999996 * v / 0.35) : (0.75 + -0.63 * (v - 0.35) / 0.65)) + 0.06 * (Hash((int)Math.Floor(u * 64.0), (int)Math.Floor(v * 16.0)) - 0.5));
			break;
		case "bubbles":
		{
			int x3 = (int)Math.Floor(u * 5.0);
			double num11 = p / 5.0;
			double num12 = (0.2 + 0.6 * Hash(x3, 1)) * num11;
			double num13 = 0.2 + 0.6 * Hash(x3, 2);
			double num14 = 0.16 + 0.14 * Hash(x3, 3);
			double x4 = Math.Sqrt(Math.Pow(Frac(u * 5.0) * num11 - num12, 2.0) + Math.Pow(v - num13, 2.0));
			num = Clamp01(0.18 + 0.82 * (Smooth(num14, num14 - 0.06, x4) * 0.55 + Gauss(x4, num14 - 0.03, 0.03) * 0.6));
			break;
		}
		case "scan":
			num = ((Frac(v * 4.0) < 0.5) ? 0.92 : 0.72) * ((Hash((int)Math.Floor(u * 12.0), (int)Math.Floor(v * 4.0) + 40) > 0.88) ? 0.35 : 1.0);
			break;
		case "segments":
			return (R: 0.75 + 0.25 * (1.0 - v), G: 0.75 + 0.25 * (1.0 - v), B: 0.75 + 0.25 * (1.0 - v), A: (!(u > 0.9)) ? 1 : 0);
		case "police":
		{
			double num6 = 0.8 + 0.2 * Math.Sin(Math.PI * v);
			if (u < 0.47)
			{
				return (R: 1.0 * num6, G: 0.13 * num6, B: 0.15 * num6, A: 1.0);
			}
			if (u > 0.53)
			{
				return (R: 0.13 * num6, G: 0.38 * num6, B: 1.0 * num6, A: 1.0);
			}
			return (R: 0.05, G: 0.05, B: 0.05, A: 1.0);
		}
		case "nebula":
		{
			double h = 0.72 + 0.1 * Math.Sin(Math.PI * 2.0 * u) + 0.05 * Math.Sin(Math.PI * 2.0 * (2.0 * u + v));
			double x = 0.14 + 0.16 * (1.0 - v) + 0.08 * Math.Sin(Math.PI * 2.0 * (3.0 * u + 0.5 * v));
			(double, double, double) tuple = Hsl(h, 0.75, Clamp01(x));
			return (R: tuple.Item1, G: tuple.Item2, B: tuple.Item3, A: 1.0);
		}
		case "stars":
		{
			int num2 = (int)Math.Floor(u * 16.0);
			int num3 = (int)Math.Floor(v * 4.0);
			if (Hash(num2 + 7, num3 + 3) <= 0.86)
			{
				return (R: 1.0, G: 1.0, B: 1.0, A: 0.0);
			}
			double num4 = Math.Max(Math.Abs(Frac(u * 16.0) - 0.5), Math.Abs(Frac(v * 4.0) - 0.5)) * 2.0;
			return (R: 1.0, G: 1.0, B: 1.0, A: Clamp01(1.0 - num4 * 1.8));
		}
		default:
			num = 0.5;
			break;
		}
		num = Clamp01(num);
		return (R: num, G: num, B: num, A: 1.0);
	}

	private static double PulseB(string? fn, double t)
	{
		return fn switch
		{
			"pulse" => 0.45 + 0.55 * (0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * t)), 
			"breath" => 0.3 + 0.7 * (0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * t)), 
			"heart" => 0.25 + 0.75 * Math.Max(Gauss(t, 0.12, 0.05), 0.7 * Gauss(t, 0.32, 0.05)), 
			"neon" => (Hash((int)Math.Floor(t * 24.0), 7) > 0.8) ? 0.3 : 1.0, 
			"alarm" => 0.3 + 0.7 * Gauss(t, 0.2, 0.12), 
			"twinkle" => 0.35 + 0.65 * (0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * t)), 
			_ => 1.0, 
		};
	}

	private static int FrameCount(Layer l, double speed, bool rate)
	{
		if (l.Kind == Kind.Static)
		{
			return 1;
		}
		if (rate)
		{
			return 30;
		}
		return Math.Clamp((int)Math.Round(((l.Kind == Kind.Steps) ? (l.Cycle / speed) : Math.Min(8.0, l.Cycle / speed)) * 30.0), 4, 240);
	}

	private static List<Frame> Frames(Layer l, double speed, bool rate)
	{
		int num = FrameCount(l, speed, rate);
		List<Frame> list = new List<Frame>(num);
		for (int i = 0; i < num; i++)
		{
			double num2 = (double)i / (double)num;
			switch (l.Kind)
			{
			case Kind.Static:
				list.Add(new Frame(0.0, 0.0, 1.0, 0, 0, 0));
				break;
			case Kind.Scroll:
				list.Add(new Frame(num2, 0.0, 1.0, 0, 0, 0));
				break;
			case Kind.Rise:
				list.Add(new Frame(0.0, 0.0 - num2, 1.0, 0, 0, 0));
				break;
			case Kind.Pulse:
				list.Add(new Frame(0.0, 0.0, PulseB(l.Pulse, num2), 0, 0, 0));
				break;
			case Kind.Steps:
			{
				if (l.Steps == "police")
				{
					(double, double) tuple = PoliceSteps[Math.Min(PoliceSteps.Length - 1, i * PoliceSteps.Length / num)];
					list.Add(new Frame(tuple.Item1, 0.0, tuple.Item2, 0, 0, 0));
					break;
				}
				int num3 = i * 60 / num;
				if (!(Hash(num3 / 3, 3) > 0.78))
				{
					list.Add(new Frame(0.0, 0.0, 1.0, 0, 0, 0));
					break;
				}
				bool flag = Hash(num3, 2) > 0.5;
				list.Add(new Frame((Hash(num3, 1) - 0.5) * 0.5, 0.0, 1.0, flag ? 80 : 0, (!flag) ? 70 : 0, 90));
				break;
			}
			}
		}
		return list;
	}

	private static (double R, double G, double B) Rgb(string? hex, string fallback)
	{
		return P(hex) ?? P(fallback).Value;
		static (double, double, double)? P(string? h)
		{
			if (string.IsNullOrWhiteSpace(h))
			{
				return null;
			}
			string text = h.Trim().TrimStart('#');
			if (text.Length != 6 || !int.TryParse(text, NumberStyles.HexNumber, null, out var result))
			{
				return null;
			}
			return ((double)((result >> 16) & 0xFF) / 255.0, (double)((result >> 8) & 0xFF) / 255.0, (double)(result & 0xFF) / 255.0);
		}
	}

	private static ((double R, double G, double B) From, (double R, double G, double B) To) Colors(Style s, MinimapBarFxSpec sp, bool hp)
	{
		(double, double, double) item = Rgb(sp.To, s.DefTo ?? (hp ? "#E8FFF4" : "#DCEEFF"));
		(double, double, double) tuple = Rgb(sp.From, s.DefFrom ?? (hp ? "#1E5E46" : "#1E3A5F"));
		double num = Math.Clamp(sp.Power, 0.0, 100.0) / 100.0;
		tuple = (item.Item1 + (tuple.Item1 - item.Item1) * num, item.Item2 + (tuple.Item2 - item.Item2) * num, item.Item3 + (tuple.Item3 - item.Item3) * num);
		return (From: tuple, To: item);
	}

	private static double PeriodOf(Layer l, double aspect)
	{
		if (!(l.Span > 0.0))
		{
			return Math.Max(0.5, l.Period);
		}
		return Math.Max(0.5, l.Span * aspect);
	}

	private static bool Moves(Layer l)
	{
		Kind kind = l.Kind;
		if (kind == Kind.Scroll || kind == Kind.Steps)
		{
			return true;
		}
		return false;
	}

	private static byte[] Bitmap(Layer l, double p, int w, int periods, (double R, double G, double B) from, (double R, double G, double B) to, out int width, out int height)
	{
		int num = ((l.Kind == Kind.Rise) ? 32 : 16);
		width = w * periods;
		height = num;
		byte[] array = new byte[w * num * 4];
		for (int i = 0; i < num; i++)
		{
			for (int j = 0; j < w; j++)
			{
				double num2 = 0.0;
				double num3 = 0.0;
				double num4 = 0.0;
				double num5 = 0.0;
				for (int k = 0; k < 2; k++)
				{
					for (int m = 0; m < 2; m++)
					{
						double u = ((double)j + ((double)m + 0.5) / 2.0) / (double)w;
						double v = Frac(((double)i + ((double)k + 0.5) / 2.0) / 16.0);
						(double, double, double, double) tuple = Sample(l.Pat, u, v, p);
						num2 += tuple.Item1 * tuple.Item4;
						num3 += tuple.Item2 * tuple.Item4;
						num4 += tuple.Item3 * tuple.Item4;
						num5 += tuple.Item4;
					}
				}
				double x = num5 / 4.0;
				if (num5 > 1E-09)
				{
					num2 /= num5;
					num3 /= num5;
					num4 /= num5;
				}
				double x2;
				double x3;
				double x4;
				if (l.Mode == Mode.Map)
				{
					x2 = from.R + (to.R - from.R) * num2;
					x3 = from.G + (to.G - from.G) * num3;
					x4 = from.B + (to.B - from.B) * num4;
				}
				else
				{
					x2 = num2;
					x3 = num3;
					x4 = num4;
				}
				int num6 = (i * w + j) * 4;
				array[num6] = (byte)Math.Round(Clamp01(x2) * 255.0);
				array[num6 + 1] = (byte)Math.Round(Clamp01(x3) * 255.0);
				array[num6 + 2] = (byte)Math.Round(Clamp01(x4) * 255.0);
				array[num6 + 3] = (byte)Math.Round(Clamp01(x) * 255.0);
			}
		}
		byte[] array2 = new byte[width * num * 4];
		for (int n = 0; n < num; n++)
		{
			for (int num7 = 0; num7 < periods; num7++)
			{
				Array.Copy(array, n * w * 4, array2, (n * width + num7 * w) * 4, w * 4);
			}
		}
		return array2;
	}

	internal static (double Aspect, double Cover) Geometry(MinimapTweaks t, bool hp)
	{
		double num = 14.833333333333334;
		double val = 14.833333333333334;
		MinimapScriptTweaksService.SplitBarPlace? splitBarPlace = MinimapScriptTweaksService.SplitPlace(t, hp);
		if (splitBarPlace.HasValue)
		{
			MinimapScriptTweaksService.SplitBarPlace valueOrDefault = splitBarPlace.GetValueOrDefault();
			num = Math.Clamp((hp ? t.BarHpLen : t.BarArLen) ?? 89.0, 4.0, 200.0) / Math.Max(0.5, valueOrDefault.Th);
			val = Math.Max(val, valueOrDefault.Len / valueOrDefault.Th);
		}
		else
		{
			double num2 = Math.Clamp(t.BarScale, 30.0, 200.0);
			double num3 = Math.Clamp(t.BarScaleY ?? t.BarScale, 30.0, 200.0);
			num = 14.833333333333334 * num2 / num3;
			val = 18.541666666666668;
		}
		double val2 = Math.Max(num, val) * 1.12 + 1.0;
		return (Aspect: num, Cover: Math.Min(val2, 420.0));
	}

	private static int Fx(double v)
	{
		return (int)Math.Round(v * 65536.0, MidpointRounding.AwayFromZero);
	}

	private static void WriteMatrix(MgSwf.BitWriter bw, double tx, double ty)
	{
		bw.WriteBits(0, 1);
		bw.WriteBits(0, 1);
		int num = (int)Math.Round(tx);
		int num2 = (int)Math.Round(ty);
		int num3 = Math.Max(MgSwf.SignedBits(num), MgSwf.SignedBits(num2));
		bw.WriteBits(num3, 5);
		bw.WriteBits(num, num3);
		bw.WriteBits(num2, num3);
		bw.Align();
	}

	private static void WriteCx(MgSwf.BitWriter bw, int[] cx)
	{
		int num = Math.Max(2, cx.Select(MgSwf.SignedBits).Max());
		bw.WriteBits(1, 1);
		bw.WriteBits(1, 1);
		bw.WriteBits(num, 4);
		for (int i = 0; i < 8; i++)
		{
			bw.WriteBits(cx[i], num);
		}
		bw.Align();
	}

	private static byte[] Tag(int code, byte[] body)
	{
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(MgSwf.TagHeader(code, body.Length));
		memoryStream.Write(body);
		return memoryStream.ToArray();
	}

	private static byte[] Po2(int depth, int charId, double tx, double ty, int[]? cx, string? name, bool forceMatrix = true)
	{
		MgSwf.BitWriter bitWriter = new MgSwf.BitWriter();
		bool flag = charId < 0;
		int num = (flag ? 1 : 2) | (forceMatrix ? 4 : 0) | ((cx != null) ? 8 : 0) | ((name != null) ? 32 : 0);
		bitWriter.WriteByte((byte)num);
		bitWriter.WriteUInt16((ushort)depth);
		if (!flag)
		{
			bitWriter.WriteUInt16((ushort)charId);
		}
		if (forceMatrix)
		{
			WriteMatrix(bitWriter, tx, ty);
		}
		if (cx != null)
		{
			WriteCx(bitWriter, cx);
		}
		byte[] array = bitWriter.ToArray();
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(array);
		if (name != null)
		{
			memoryStream.Write(Encoding.ASCII.GetBytes(name));
			memoryStream.WriteByte(0);
		}
		return Tag(26, memoryStream.ToArray());
	}

	private static byte[] Po2(int depth, int charId, SwfMatrix m, int[] cx, string name)
	{
		MgSwf.BitWriter bitWriter = new MgSwf.BitWriter();
		bitWriter.WriteByte(46);
		bitWriter.WriteUInt16((ushort)depth);
		bitWriter.WriteUInt16((ushort)charId);
		MinimapBarKitService.WriteMatrix(bitWriter, m);
		WriteCx(bitWriter, cx);
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(bitWriter.ToArray());
		memoryStream.Write(Encoding.ASCII.GetBytes(name));
		memoryStream.WriteByte(0);
		return Tag(26, memoryStream.ToArray());
	}

	private static byte[] Sprite(int id, List<List<byte[]>> frames)
	{
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(BitConverter.GetBytes((ushort)id));
		memoryStream.Write(BitConverter.GetBytes((ushort)Math.Max(1, frames.Count)));
		foreach (List<byte[]> frame in frames)
		{
			foreach (byte[] item in frame)
			{
				memoryStream.Write(item);
			}
			memoryStream.Write("@\0"u8);
		}
		memoryStream.Write(new byte[2] { 0, 0 });
		return Tag(39, memoryStream.ToArray());
	}

	private static int BuildWrapper(MemoryStream defs, MinimapBarFxSpec sp, MinimapTweaks t, bool hp, bool hit, (double Aspect, double Cover) geo, ref int nextId)
	{
		Style style = Catalog[sp.Style];
		(double Aspect, double Cover) tuple = geo;
		double item = tuple.Aspect;
		double item2 = tuple.Cover;
		((double R, double G, double B) From, (double R, double G, double B) To) tuple2 = Colors(style, sp, hp);
		(double, double, double) item3 = tuple2.From;
		(double, double, double) item4 = tuple2.To;
		double speed = Math.Clamp(sp.Speed, 0.25, 3.0);
		double num = Math.Clamp(sp.Power, 0.0, 100.0) / 100.0;
		bool hasValue = style.Rate.HasValue;
		List<(int, double)> list = new List<(int, double)>();
		Layer[] layers = style.Layers;
		foreach (Layer layer in layers)
		{
			double num2 = PeriodOf(layer, item);
			bool flag = Moves(layer);
			int num3 = (int)Math.Ceiling(item2 / num2) + (flag ? 1 : 0);
			double num4 = 16.0;
			if (num2 * num4 * (double)num3 > 4096.0)
			{
				num4 = 4096.0 / (num2 * (double)num3);
			}
			int w = Math.Max(4, (int)Math.Round(num2 * num4));
			byte[] rgba = Bitmap(layer, num2, w, num3, item3, item4, out var width, out var height);
			int num5 = nextId++;
			int num6 = nextId++;
			int num7 = (int)Math.Round(num2 * 200.0);
			int num8 = (flag ? (-num7) : 0);
			int item5 = ((layer.Kind == Kind.Rise) ? 400 : 200);
			defs.Write(MinimapHitBitmapService.BuildDefineBitsLossless2(num5, width, height, rgba));
			defs.Write(MinimapHitBitmapService.BuildBitmapRectShape(num6, num5, (X0: num8, Y0: 0, X1: num8 + num7 * num3, Y1: item5), width, height));
			List<List<byte[]>> list2 = new List<List<byte[]>>();
			Frame? frame = null;
			foreach (Frame item8 in Frames(layer, speed, hasValue))
			{
				int[] array = null;
				if (Math.Abs(item8.B - 1.0) > 1E-06 || item8.Ar != 0 || item8.Ag != 0 || item8.Ab != 0)
				{
					int num9 = (int)Math.Round(item8.B * 256.0);
					if (layer.Mode == Mode.Light)
					{
						int[] array2 = new int[8] { 256, 256, 256, 0, 0, 0, 0, 0 };
						array2[3] = num9;
						array = array2;
					}
					else
					{
						double num10 = ((layer.Mode == Mode.Map) ? (1.0 - item8.B) : 0.0);
						array = new int[8]
						{
							num9,
							num9,
							num9,
							256,
							(int)Math.Round(item3.Item1 * 255.0 * num10) + item8.Ar,
							(int)Math.Round(item3.Item2 * 255.0 * num10) + item8.Ag,
							(int)Math.Round(item3.Item3 * 255.0 * num10) + item8.Ab,
							0
						};
					}
				}
				List<byte[]> list3 = new List<byte[]>();
				double tx = item8.Dx * (double)num7;
				double ty = item8.Dy * 200.0;
				if (!frame.HasValue)
				{
					list3.Add(Po2(1, num6, tx, ty, array, null));
				}
				else if (frame.Value != item8)
				{
					list3.Add(Po2(1, -1, tx, ty, array ?? Identity, null));
				}
				list2.Add(list3);
				frame = item8;
			}
			int num11 = nextId++;
			defs.Write(Sprite(num11, list2));
			double item6 = layer.Alpha * ((layer.Mode == Mode.Light) ? num : 1.0);
			list.Add((num11, item6));
		}
		List<byte[]> list4 = new List<byte[]>();
		for (int j = 0; j < list.Count; j++)
		{
			var (charId, num12) = list[j];
			object obj;
			if (!(num12 < 0.999))
			{
				obj = null;
			}
			else
			{
				obj = new int[8] { 256, 256, 256, 0, 0, 0, 0, 0 };
				((int[])obj)[3] = (int)Math.Round(num12 * 256.0);
			}
			int[] cx = (int[])obj;
			list4.Add(Po2(j + 1, charId, 0.0, 0.0, cx, "l" + j));
		}
		if (hit)
		{
			int num13 = nextId++;
			int num14 = nextId++;
			int item7 = (int)Math.Round(item2 * 200.0);
			defs.Write(MinimapBarShadowService.BuildSolidRectShape3(num13, (X0: 0, Y0: 0, X1: item7, Y1: 200), byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue));
			defs.Write(Sprite(num14, new List<List<byte[]>>
			{
				new List<byte[]> { Po2(1, num13, 0.0, 0.0, null, null) }
			}));
			list4.Add(Po2(20, num14, 0.0, 0.0, new int[8] { 256, 256, 256, 0, 0, 0, 0, 0 }, "mgHit"));
		}
		int num15 = nextId++;
		defs.Write(Sprite(num15, new List<List<byte[]>> { list4 }));
		return num15;
	}

	public static byte[]? Apply(byte[] gfxBytes, MinimapTweaks t, out string? error, out int groups, List<string>? notes = null)
	{
		error = null;
		groups = 0;
		MinimapBarFxSpec minimapBarFxSpec = HpSpec(t);
		MinimapBarFxSpec minimapBarFxSpec2 = ArSpec(t);
		if ((object)minimapBarFxSpec == null && (object)minimapBarFxSpec2 == null)
		{
			return gfxBytes;
		}
		if (gfxBytes == null || gfxBytes.Length < 32 || gfxBytes[0] != 71 || gfxBytes[1] != 70 || gfxBytes[2] != 88)
		{
			error = "gfx не распознан";
			return null;
		}
		try
		{
			byte[] d = gfxBytes;
			List<MgSwf.Tag> list = MgSwf.WalkTop(d, out var tagStart);
			Dictionary<int, MgSwf.Tag> sprites = MgSwf.IndexSprites(d, list);
			int num = MgSwf.ExportId(d, list, "HEALTH_ARMOUR_ABILITY_SMALL") ?? (-1);
			int cid = MgSwf.ExportId(d, list, "HEALTH_ARMOUR_ABILITY_BIG") ?? (-1);
			List<(int, MgSwf.Po2Info)> list2 = GroupsIn(num);
			List<(int, MgSwf.Po2Info)> list3 = GroupsIn(cid);
			if (list2.Count + list3.Count == 0)
			{
				error = "группа полос healthArmourMC не найдена";
				return gfxBytes;
			}
			MinimapScriptTweaksService.SplitBarPlace? hpPlace = MinimapScriptTweaksService.SplitPlace(t, hp: true);
			MinimapScriptTweaksService.SplitBarPlace? arPlace = MinimapScriptTweaksService.SplitPlace(t, hp: false);
			bool split = hpPlace.HasValue && arPlace.HasValue;
			(Dictionary<int, (int X0, int Y0, int X1, int Y1)>, Dictionary<int, MgSwf.Tag> sprites) idx = (MgSwf.IndexShapeBounds(d, list), sprites: sprites);
			(double Sx, double Sy)? smallScale = MinimapScriptTweaksService.SmallBarGroupScale(t);
			List<(int Gid, bool Small, Func<bool, MgSwf.Po2Info, BarSlot?> Place)> targets = new List<(int, bool, Func<bool, MgSwf.Po2Info, BarSlot?>)>();
			foreach (var (item, pl) in list2)
			{
				targets.Add((item, true, PlaceFor(small: true, pl)));
			}
			foreach (var (item2, pl2) in list3)
			{
				targets.Add((item2, false, PlaceFor(small: false, pl2)));
			}
			int num2 = 0;
			foreach (MgSwf.Tag item4 in list)
			{
				bool flag = item4.Code == 39 || MgSwf.IsDefineWithId(item4.Code);
				if (!flag)
				{
					int code = item4.Code;
					bool flag2 = ((code == 1001 || code == 1005 || (uint)(code - 1008) <= 1u) ? true : false);
					flag = flag2;
				}
				if (flag && item4.BodyEnd - item4.BodyStart >= 2)
				{
					int num3 = MgSwf.U16(d, item4.BodyStart);
					if (num3 < 65535 && num3 > num2)
					{
						num2 = num3;
					}
				}
			}
			int nextId = num2 + 1;
			MemoryStream memoryStream = new MemoryStream();
			bool valueOrDefault = t.BarFxHit == true;
			int hpWrap = (((object)minimapBarFxSpec != null) ? BuildWrapper(memoryStream, minimapBarFxSpec, t, hp: true, valueOrDefault, Geo(isHp: true), ref nextId) : (-1));
			int arWrap = (((object)minimapBarFxSpec2 != null) ? BuildWrapper(memoryStream, minimapBarFxSpec2, t, hp: false, valueOrDefault, Geo(isHp: false), ref nextId) : (-1));
			if (nextId >= 65535)
			{
				error = "нет свободных id";
				return gfxBytes;
			}
			List<string> list4 = new List<string>();
			Dictionary<int, byte[]> rewritten = new Dictionary<int, byte[]>();
			Dictionary<int, byte[]> clones = new Dictionary<int, byte[]>();
			int num4 = -1;
			int num5 = -1;
			foreach (int gid in from x in targets.Select(((int Gid, bool Small, Func<bool, MgSwf.Po2Info, BarSlot?> Place) x) => x.Gid).Distinct()
				orderby x
				select x)
			{
				if (!sprites.TryGetValue(gid, out var value))
				{
					continue;
				}
				(int, bool, Func<bool, MgSwf.Po2Info, BarSlot?>) tuple3 = targets.FirstOrDefault(((int Gid, bool Small, Func<bool, MgSwf.Po2Info, BarSlot?> Place) x) => x.Gid == gid && x.Small);
				(int, bool, Func<bool, MgSwf.Po2Info, BarSlot?>) tuple4 = targets.FirstOrDefault(((int Gid, bool Small, Func<bool, MgSwf.Po2Info, BarSlot?> Place) x) => x.Gid == gid && !x.Small);
				if (tuple3.Item3 != null && tuple4.Item3 != null && !SamePlace(d, value, tuple3.Item3, tuple4.Item3))
				{
					byte[] array = RewriteGroup(d, value, hpWrap, arWrap, M(tuple4.Item3), "увеличенная", list4);
					byte[] array2 = RewriteGroup(d, value, hpWrap, arWrap, M(tuple3.Item3), "обычная", list4, nextId);
					if (array != null)
					{
						rewritten[gid] = array;
						groups++;
					}
					if (array2 != null)
					{
						clones[gid] = array2;
						num4 = gid;
						num5 = nextId++;
						groups++;
					}
				}
				else
				{
					(int, bool, Func<bool, MgSwf.Po2Info, BarSlot?>) tuple5 = ((tuple3.Item3 != null) ? tuple3 : tuple4);
					byte[] array3 = RewriteGroup(d, value, hpWrap, arWrap, M(tuple5.Item3), tuple5.Item2 ? "обычная" : "увеличенная", list4);
					if (array3 != null)
					{
						rewritten[gid] = array3;
						groups++;
					}
				}
			}
			notes?.AddRange(list4);
			if (nextId >= 65535)
			{
				error = "нет свободных id";
				return gfxBytes;
			}
			if (rewritten.Count == 0 && clones.Count == 0)
			{
				error = ((list4.Count > 0) ? "не найдена форма полос - анимации негде встать" : "в группе полос нет healthBar / armourBar");
				return gfxBytes;
			}
			byte[] array4 = null;
			int num6 = -1;
			if (num5 >= 0 && sprites.TryGetValue(num, out var value2))
			{
				array4 = new byte[value2.End - value2.Start];
				Array.Copy(d, value2.Start, array4, 0, array4.Length);
				num6 = value2.Start;
				foreach (MgSwf.Tag item5 in MgSwf.Walk(d, value2.BodyStart + 4, value2.BodyEnd))
				{
					if (item5.Code != 26)
					{
						continue;
					}
					MgSwf.Po2Info? po2Info = MgSwf.ParsePlaceObject2(d, item5);
					if (po2Info.HasValue)
					{
						MgSwf.Po2Info valueOrDefault2 = po2Info.GetValueOrDefault();
						if ((valueOrDefault2.Flags & 2) != 0 && valueOrDefault2.CharId == num4)
						{
							BitConverter.GetBytes((ushort)num5).CopyTo(array4, item5.BodyStart + 3 - value2.Start);
						}
					}
				}
			}
			int num7 = list.Where((MgSwf.Tag tg) => tg.Code == 39 && tg.BodyEnd - tg.BodyStart >= 2 && (rewritten.ContainsKey(MgSwf.U16(d, tg.BodyStart)) || clones.ContainsKey(MgSwf.U16(d, tg.BodyStart)))).Min((MgSwf.Tag tg) => tg.Start);
			using (MemoryStream memoryStream2 = new MemoryStream(d.Length + (int)memoryStream.Length + clones.Values.Sum((byte[] c) => c.Length) + 256))
			{
				memoryStream2.Write(d, 0, tagStart);
				foreach (MgSwf.Tag item6 in list)
				{
					if (item6.Start == num7)
					{
						memoryStream.Position = 0L;
						memoryStream.CopyTo(memoryStream2);
					}
					if (item6.Start == num6 && array4 != null)
					{
						memoryStream2.Write(array4);
						continue;
					}
					int num8 = ((item6.Code == 39 && item6.BodyEnd - item6.BodyStart >= 2) ? MgSwf.U16(d, item6.BodyStart) : (-1));
					if (num8 >= 0 && rewritten.TryGetValue(num8, out byte[] value3))
					{
						memoryStream2.Write(value3);
					}
					else
					{
						memoryStream2.Write(d, item6.Start, item6.End - item6.Start);
					}
					if (num8 >= 0 && clones.TryGetValue(num8, out byte[] value4))
					{
						memoryStream2.Write(value4);
					}
				}
				int num9;
				if (list.Count <= 0)
				{
					num9 = d.Length;
				}
				else
				{
					num9 = list[list.Count - 1].End;
				}
				int num10 = num9;
				if (num10 < d.Length)
				{
					memoryStream2.Write(d, num10, d.Length - num10);
				}
				byte[] array5 = memoryStream2.ToArray();
				BitConverter.GetBytes((uint)array5.Length).CopyTo(array5, 4);
				return array5;
			}
			(MgSwf.Po2Info? Hp, MgSwf.Po2Info? Ar) BarsOf(int key)
			{
				if (!sprites.TryGetValue(key, out var value5))
				{
					return (Hp: null, Ar: null);
				}
				return FindBars(d, value5);
			}
			(double Aspect, double Cover) Geo(bool isHp)
			{
				(double Aspect, double Cover) tuple6 = Geometry(t, isHp);
				double num11 = tuple6.Aspect;
				double item3 = tuple6.Cover;
				double? num12 = null;
				double? num13 = null;
				foreach (var item7 in targets)
				{
					(MgSwf.Po2Info?, MgSwf.Po2Info?) tuple7 = BarsOf(item7.Gid);
					MgSwf.Po2Info? po2Info2;
					if (isHp)
					{
						(po2Info2, _) = tuple7;
					}
					else
					{
						po2Info2 = tuple7.Item2;
					}
					MgSwf.Po2Info? po2Info3 = po2Info2;
					if (po2Info3.HasValue)
					{
						MgSwf.Po2Info valueOrDefault3 = po2Info3.GetValueOrDefault();
						BarSlot? barSlot = item7.Place(isHp, valueOrDefault3);
						if (barSlot.HasValue)
						{
							BarSlot valueOrDefault4 = barSlot.GetValueOrDefault();
							if (item7.Small)
							{
								double valueOrDefault5 = num12.GetValueOrDefault();
								if (!num12.HasValue)
								{
									valueOrDefault5 = valueOrDefault4.Aspect;
									num12 = valueOrDefault5;
								}
							}
							num13 = Math.Max(num13.GetValueOrDefault(), valueOrDefault4.Aspect);
						}
					}
				}
				if (!split && num12.HasValue)
				{
					double valueOrDefault6 = num12.GetValueOrDefault();
					num11 = Math.Clamp(valueOrDefault6, 1.0, 400.0);
				}
				return (Aspect: num11, Cover: Math.Min(Math.Max(item3, Math.Max(num11, num13.GetValueOrDefault()) * 1.12 + 1.0), 420.0));
			}
			List<(int Gid, MgSwf.Po2Info Pl)> GroupsIn(int num11)
			{
				List<(int, MgSwf.Po2Info)> list5 = new List<(int, MgSwf.Po2Info)>();
				if (num11 < 0 || !sprites.TryGetValue(num11, out var value5))
				{
					return list5;
				}
				foreach (MgSwf.Tag item8 in MgSwf.Walk(d, value5.BodyStart + 4, value5.BodyEnd))
				{
					if (item8.Code == 26)
					{
						MgSwf.Po2Info? po = MgSwf.ParsePlaceObject2(d, item8);
						if (po?.Name == "healthArmourMC" && po.Value.CharId > 0 && list5.All(((int, MgSwf.Po2Info) x) => x.Item1 != po.Value.CharId))
						{
							list5.Add((po.Value.CharId, po.Value));
						}
					}
				}
				return list5;
			}
			Func<bool, MgSwf.Po2Info, BarSlot?> PlaceFor(bool small, MgSwf.Po2Info pl3)
			{
				if (small & split)
				{
					return (bool isHp, MgSwf.Po2Info _) => isHp ? new BarSlot(LayoutMatrix(hpPlace.Value), hpPlace.Value.Len / hpPlace.Value.Th) : new BarSlot(LayoutMatrix(arPlace.Value), arPlace.Value.Len / arPlace.Value.Th);
				}
				double r = (small ? SmallRatio(pl3) : MinimapScriptTweaksService.BigBarGroupStretch(t, Math.Abs(pl3.Matrix.A)));
				return (bool isHp, MgSwf.Po2Info bar) => ShapeSlot(d, bar, isHp, r, idx);
			}
			double SmallRatio(MgSwf.Po2Info po2Info2)
			{
				if (!smallScale.HasValue)
				{
					if (!(Math.Abs(po2Info2.Matrix.A) > 1E-06) || !(Math.Abs(po2Info2.Matrix.D) > 1E-06))
					{
						return 1.0;
					}
					return Math.Abs(po2Info2.Matrix.D / po2Info2.Matrix.A);
				}
				(double, double) valueOrDefault3 = smallScale.GetValueOrDefault();
				return valueOrDefault3.Item2 / valueOrDefault3.Item1;
			}
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return null;
		}
		static Func<bool, MgSwf.Po2Info, SwfMatrix?> M(Func<bool, MgSwf.Po2Info, BarSlot?> p)
		{
			return (bool h, MgSwf.Po2Info b) => p(h, b)?.M;
		}
	}

	private static (int Off, int Depth)? DepthField(byte[] d, MgSwf.Tag st)
	{
		int num = st.BodyEnd - st.BodyStart;
		switch (st.Code)
		{
		case 26:
			if (num >= 3)
			{
				return (1, MgSwf.U16(d, st.BodyStart + 1));
			}
			break;
		case 70:
			if (num >= 4)
			{
				return (2, MgSwf.U16(d, st.BodyStart + 2));
			}
			break;
		case 4:
		case 5:
			if (num >= 4)
			{
				return (2, MgSwf.U16(d, st.BodyStart + 2));
			}
			break;
		case 28:
			if (num >= 2)
			{
				return (0, MgSwf.U16(d, st.BodyStart));
			}
			break;
		}
		return null;
	}

	private static byte[]? WithClip(byte[] body, int clipDepth)
	{
		int num = body[0];
		if ((num & 0x40) != 0)
		{
			return null;
		}
		int i = 3;
		if ((num & 2) != 0)
		{
			i += 2;
		}
		if ((num & 4) != 0)
		{
			i = MgSwf.SkipMatrix(body, i);
		}
		if ((num & 8) != 0)
		{
			MgSwf.BitReader bitReader = new MgSwf.BitReader(body, i);
			int num2 = bitReader.ReadUB(1);
			int num3 = bitReader.ReadUB(1);
			int n = bitReader.ReadUB(4);
			int num4 = ((num3 == 1) ? 4 : 0) + ((num2 == 1) ? 4 : 0);
			for (int j = 0; j < num4; j++)
			{
				bitReader.ReadSB(n);
			}
			i = bitReader.AlignedPos;
		}
		if ((num & 0x10) != 0)
		{
			i += 2;
		}
		if ((num & 0x20) != 0)
		{
			for (; i < body.Length && body[i] != 0; i++)
			{
			}
			i++;
		}
		byte[] array = new byte[body.Length + 2];
		Array.Copy(body, 0, array, 0, i);
		BitConverter.GetBytes((ushort)clipDepth).CopyTo(array, i);
		Array.Copy(body, i, array, i + 2, body.Length - i);
		array[0] = (byte)(num | 0x40);
		return array;
	}

	private static (MgSwf.Po2Info? Hp, MgSwf.Po2Info? Ar) FindBars(byte[] d, MgSwf.Tag g)
	{
		MgSwf.Po2Info? item = null;
		MgSwf.Po2Info? item2 = null;
		foreach (MgSwf.Tag item3 in MgSwf.Walk(d, g.BodyStart + 4, g.BodyEnd))
		{
			if (item3.Code != 26)
			{
				continue;
			}
			MgSwf.Po2Info? po2Info = MgSwf.ParsePlaceObject2(d, item3);
			if (!po2Info.HasValue)
			{
				continue;
			}
			MgSwf.Po2Info valueOrDefault = po2Info.GetValueOrDefault();
			if ((valueOrDefault.Flags & 2) == 0)
			{
				continue;
			}
			if (valueOrDefault.Name == "healthBar")
			{
				MgSwf.Po2Info valueOrDefault2 = item.GetValueOrDefault();
				if (!item.HasValue)
				{
					valueOrDefault2 = valueOrDefault;
					item = valueOrDefault2;
				}
			}
			if (valueOrDefault.Name == "armourBar")
			{
				MgSwf.Po2Info valueOrDefault2 = item2.GetValueOrDefault();
				if (!item2.HasValue)
				{
					valueOrDefault2 = valueOrDefault;
					item2 = valueOrDefault2;
				}
			}
		}
		return (Hp: item, Ar: item2);
	}

	private static BarSlot? ShapeSlot(byte[] d, MgSwf.Po2Info bar, bool hp, double r, (Dictionary<int, (int X0, int Y0, int X1, int Y1)> Shapes, Dictionary<int, MgSwf.Tag> Sprites) idx)
	{
		(int, int, int, int)? tuple = null;
		MgSwf.Tag value2;
		if (idx.Shapes.TryGetValue(bar.CharId, out (int, int, int, int) value))
		{
			tuple = value;
		}
		else if (idx.Sprites.TryGetValue(bar.CharId, out value2))
		{
			(int, int, int, int)? tuple2 = MgSwf.SpriteContentRect(d, value2, idx.Shapes, idx.Sprites, new Dictionary<int, (int, int, int, int)?>(), 0);
			if (tuple2.HasValue)
			{
				(int, int, int, int) valueOrDefault = tuple2.GetValueOrDefault();
				tuple = valueOrDefault;
			}
		}
		if (tuple.HasValue)
		{
			(int, int, int, int) valueOrDefault2 = tuple.GetValueOrDefault();
			if (valueOrDefault2.Item4 - valueOrDefault2.Item2 > 0 && valueOrDefault2.Item3 - valueOrDefault2.Item1 > 0)
			{
				if (!(r > 0.001) || !double.IsFinite(r))
				{
					r = 1.0;
				}
				double num = (double)(valueOrDefault2.Item4 - valueOrDefault2.Item2) / 200.0;
				double num2 = (double)(valueOrDefault2.Item3 - valueOrDefault2.Item1) * (hp ? 1.0 : 2.049);
				(double, double, double, double, int, int) matrix = bar.Matrix;
				if (Math.Abs(matrix.Item2) < 1E-06 && Math.Abs(matrix.Item3) < 1E-06 && Math.Abs(matrix.Item4) > 1E-06)
				{
					double num3 = matrix.Item4 * num;
					double a = (double)((!(matrix.Item1 < 0.0)) ? 1 : (-1)) * Math.Abs(num3) * r;
					return new BarSlot(Aspect: num2 / (Math.Abs(matrix.Item4) * (double)(valueOrDefault2.Item4 - valueOrDefault2.Item2) * r), M: new SwfMatrix(a, 0.0, 0.0, num3, matrix.Item1 * (double)valueOrDefault2.Item1 + (double)matrix.Item5, matrix.Item4 * (double)valueOrDefault2.Item2 + (double)matrix.Item6));
				}
				double num4 = Math.Sqrt(matrix.Item3 * matrix.Item3 + matrix.Item4 * matrix.Item4) * (double)(valueOrDefault2.Item4 - valueOrDefault2.Item2);
				return new BarSlot(new SwfMatrix(matrix.Item1 * num, matrix.Item2 * num, matrix.Item3 * num, matrix.Item4 * num, matrix.Item1 * (double)valueOrDefault2.Item1 + matrix.Item3 * (double)valueOrDefault2.Item2 + (double)matrix.Item5, matrix.Item2 * (double)valueOrDefault2.Item1 + matrix.Item4 * (double)valueOrDefault2.Item2 + (double)matrix.Item6), (num4 > 0.0) ? (num2 / num4) : 14.833333333333334);
			}
		}
		return null;
	}

	private static bool SamePlace(byte[] d, MgSwf.Tag g, Func<bool, MgSwf.Po2Info, BarSlot?> a, Func<bool, MgSwf.Po2Info, BarSlot?> b)
	{
		(MgSwf.Po2Info? Hp, MgSwf.Po2Info? Ar) tuple = FindBars(d, g);
		MgSwf.Po2Info? item = tuple.Hp;
		MgSwf.Po2Info? item2 = tuple.Ar;
		(bool, MgSwf.Po2Info?)[] array = new (bool, MgSwf.Po2Info?)[2]
		{
			(true, item),
			(false, item2)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (arg, po2Info) = array[i];
			if (!po2Info.HasValue)
			{
				continue;
			}
			MgSwf.Po2Info valueOrDefault = po2Info.GetValueOrDefault();
			SwfMatrix? swfMatrix = a(arg, valueOrDefault)?.M;
			SwfMatrix? swfMatrix2 = b(arg, valueOrDefault)?.M;
			if (!swfMatrix.HasValue != !swfMatrix2.HasValue)
			{
				return false;
			}
			if (!swfMatrix.HasValue)
			{
				continue;
			}
			SwfMatrix valueOrDefault2 = swfMatrix.GetValueOrDefault();
			if (swfMatrix2.HasValue)
			{
				SwfMatrix valueOrDefault3 = swfMatrix2.GetValueOrDefault();
				if (Math.Abs(valueOrDefault2.A - valueOrDefault3.A) > 1E-06 || Math.Abs(valueOrDefault2.B - valueOrDefault3.B) > 1E-06 || Math.Abs(valueOrDefault2.C - valueOrDefault3.C) > 1E-06 || Math.Abs(valueOrDefault2.D - valueOrDefault3.D) > 1E-06 || Math.Abs(valueOrDefault2.Tx - valueOrDefault3.Tx) > 0.5 || Math.Abs(valueOrDefault2.Ty - valueOrDefault3.Ty) > 0.5)
				{
					return false;
				}
			}
		}
		return true;
	}

	internal static SwfMatrix LayoutMatrix(MinimapScriptTweaksService.SplitBarPlace p)
	{
		double num = p.Th * 20.0 / 200.0;
		return new SwfMatrix(p.Cos * num, p.Sin * num, (0.0 - p.Sin) * num, p.Cos * num, p.X * 20.0, p.Y * 20.0);
	}

	private static byte[]? RewriteGroup(byte[] d, MgSwf.Tag g, int hpWrap, int arWrap, Func<bool, MgSwf.Po2Info, SwfMatrix?> place, string map, List<string> misses, int? newId = null)
	{
		List<MgSwf.Tag> list = MgSwf.Walk(d, g.BodyStart + 4, g.BodyEnd);
		HashSet<int> hashSet = new HashSet<int>();
		MgSwf.Tag? tag = null;
		MgSwf.Tag? tag2 = null;
		SwfMatrix swfMatrix = default;
		SwfMatrix swfMatrix2 = default;
		int num = -1;
		int num2 = -1;
		bool flag = false;
		bool flag2 = false;
		foreach (MgSwf.Tag item in list)
		{
			(int, int)? tuple = DepthField(d, item);
			if (tuple.HasValue)
			{
				hashSet.Add(tuple.GetValueOrDefault().Item2);
			}
			if (item.Code != 26)
			{
				continue;
			}
			MgSwf.Po2Info? po2Info = MgSwf.ParsePlaceObject2(d, item);
			if (!po2Info.HasValue || (po2Info.Value.Flags & 2) == 0)
			{
				continue;
			}
			bool flag3 = po2Info.Value.Name == "healthBar" && !flag && hpWrap >= 0;
			bool flag4 = po2Info.Value.Name == "armourBar" && !flag2 && arWrap >= 0;
			if (!flag3 && !flag4)
			{
				continue;
			}
			if (flag3)
			{
				flag = true;
			}
			else
			{
				flag2 = true;
			}
			SwfMatrix? swfMatrix3 = place(flag3, po2Info.Value);
			if (swfMatrix3.HasValue)
			{
				SwfMatrix valueOrDefault = swfMatrix3.GetValueOrDefault();
				if (flag3)
				{
					tag = item;
					num = po2Info.Value.Depth;
					swfMatrix = valueOrDefault;
				}
				else
				{
					tag2 = item;
					num2 = po2Info.Value.Depth;
					swfMatrix2 = valueOrDefault;
				}
			}
			else
			{
				misses.Add($"Анимация полос не легла на {(flag3 ? "HP" : "броню")} ({map} миникарта): не найдена форма полосы (символ {po2Info.Value.CharId}) - полоса оставлена ровной.");
			}
		}
		if (!tag.HasValue && !tag2.HasValue)
		{
			return null;
		}
		int num3;
		int num4;
		if (num < 0 || !hashSet.Contains(num + 1))
		{
			if (num2 >= 0)
			{
				num3 = ((!hashSet.Contains(num2 + 1)) ? 1 : 0);
				if (num3 == 0)
				{
					goto IL_026d;
				}
			}
			else
			{
				num3 = 1;
			}
			num4 = 1;
			goto IL_0271;
		}
		num3 = 0;
		goto IL_026d;
		IL_0271:
		int num5 = num4;
		if (num3 == 0 && hashSet.Count > 0 && hashSet.Max() * 2 + 1 > 65535)
		{
			return null;
		}
		using (MemoryStream memoryStream = new MemoryStream())
		{
			if (newId.HasValue)
			{
				int valueOrDefault2 = newId.GetValueOrDefault();
				memoryStream.Write(BitConverter.GetBytes((ushort)valueOrDefault2));
				memoryStream.Write(d, g.BodyStart + 2, 2);
			}
			else
			{
				memoryStream.Write(d, g.BodyStart, 4);
			}
			foreach (MgSwf.Tag item2 in list)
			{
				int num6;
				if (tag.HasValue)
				{
					MgSwf.Tag valueOrDefault3 = tag.GetValueOrDefault();
					num6 = ((item2.Start == valueOrDefault3.Start) ? 1 : 0);
				}
				else
				{
					num6 = 0;
				}
				bool flag5 = (byte)num6 != 0;
				int num7;
				if (tag2.HasValue)
				{
					MgSwf.Tag valueOrDefault4 = tag2.GetValueOrDefault();
					num7 = ((item2.Start == valueOrDefault4.Start) ? 1 : 0);
				}
				else
				{
					num7 = 0;
				}
				bool flag6 = (byte)num7 != 0;
				(int, int)? tuple2 = DepthField(d, item2);
				if (!flag5 && !flag6 && (num5 == 1 || !tuple2.HasValue))
				{
					memoryStream.Write(d, item2.Start, item2.End - item2.Start);
					continue;
				}
				byte[] array = new byte[item2.BodyEnd - item2.BodyStart];
				Array.Copy(d, item2.BodyStart, array, 0, array.Length);
				if (num5 != 1 && tuple2.HasValue)
				{
					(int, int) valueOrDefault5 = tuple2.GetValueOrDefault();
					BitConverter.GetBytes((ushort)(valueOrDefault5.Item2 * num5)).CopyTo(array, valueOrDefault5.Item1);
				}
				if (flag5 | flag6)
				{
					int num8 = (flag5 ? num : num2) * num5 + 1;
					byte[] array2 = WithClip(array, num8);
					if (array2 != null)
					{
						memoryStream.Write(Tag(26, array2));
						memoryStream.Write(Po2(num8, flag5 ? hpWrap : arWrap, flag5 ? swfMatrix : swfMatrix2, Identity, flag5 ? "mgHpFill" : "mgArFill"));
						continue;
					}
				}
				memoryStream.Write(Tag(item2.Code, array));
			}
			return Tag(39, memoryStream.ToArray());
		}
		IL_026d:
		num4 = 2;
		goto IL_0271;
	}
}
