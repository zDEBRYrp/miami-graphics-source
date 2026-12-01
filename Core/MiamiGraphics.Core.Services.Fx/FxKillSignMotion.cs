using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Fx;

public static class FxKillSignMotion
{
	public static readonly string[] Legacy = new string[4] { "pop", "fade", "rise", "none" };

	public static readonly string[] Anims = new string[11]
	{
		"pop", "fade", "rise", "none", "spin", "pulse", "swing", "coin", "punch", "drop",
		"custom"
	};

	public static readonly IReadOnlyDictionary<string, FxSignMotion> Presets = new Dictionary<string, FxSignMotion>(StringComparer.Ordinal)
	{
		["spin"] = new FxSignMotion
		{
			In = "spin",
			Loop = "spin",
			Spin = 360.0,
			Out = "shrink"
		},
		["pulse"] = new FxSignMotion
		{
			In = "pop",
			Loop = "pulse",
			Amp = 0.8,
			Tempo = 2.5,
			Out = "fade"
		},
		["swing"] = new FxSignMotion
		{
			In = "fade",
			Loop = "swing",
			Amp = 0.7,
			Tempo = 1.25,
			Out = "fade"
		},
		["coin"] = new FxSignMotion
		{
			In = "zoom",
			Loop = "coin",
			Tempo = 1.5,
			Out = "fade"
		},
		["punch"] = new FxSignMotion
		{
			In = "zoom",
			Loop = "shake",
			Amp = 0.6,
			Tempo = 6.0,
			Out = "fade"
		},
		["drop"] = new FxSignMotion
		{
			In = "drop",
			Loop = "none",
			Out = "fade"
		}
	};

	public static FxSignMotion? MotionOf(FxKillSignPart part)
	{
		if (!(part.Anim == "custom"))
		{
			if (!Presets.TryGetValue(part.Anim, out FxSignMotion value))
			{
				return null;
			}
			return value;
		}
		return part.Motion ?? new FxSignMotion();
	}

	public static FxKillSignKey? Pose(FxKillSignPart part, double t)
	{
		double num = Math.Max(0.2, (double)part.DurationMs / 1000.0);
		if (t < 0.0 || t >= num)
		{
			return null;
		}
		FxSignMotion fxSignMotion = MotionOf(part);
		return (fxSignMotion == null) ? LegacyPose(part.Anim, part.Opacity, t, num) : MotionPose(fxSignMotion, part.Opacity, t, num);
	}

	public static List<FxKillSignKey> Keys(FxKillSignPart part, double fps)
	{
		double num = Math.Max(0.2, (double)part.DurationMs / 1000.0);
		int num2 = Math.Max(2, (int)Math.Round(num * fps));
		List<FxKillSignKey> list = new List<FxKillSignKey>(num2);
		FxKillSignKey fxKillSignKey = new FxKillSignKey(1.0, 1.0, 0.0, 0.0, 0.0, 0.0);
		for (int i = 0; i < num2; i++)
		{
			FxKillSignKey fxKillSignKey2 = Pose(part, (double)i / fps) ?? fxKillSignKey;
			fxKillSignKey = fxKillSignKey2;
			list.Add(new FxKillSignKey(R4(fxKillSignKey2.Sx), R4(fxKillSignKey2.Sy), R4(fxKillSignKey2.Rot), R4(fxKillSignKey2.Dx), R4(fxKillSignKey2.Dy), R4(fxKillSignKey2.Alpha)));
		}
		return list;
	}

	internal static double R4(double v)
	{
		double num = Math.Round(v, 4);
		if (num != 0.0)
		{
			return num;
		}
		return 0.0;
	}

	private static FxKillSignKey LegacyPose(string anim, double opacity, double t, double d)
	{
		double num = d - t;
		double num2 = Math.Min(0.25, d / 3.0);
		double num3 = ((num < num2) ? Clamp01(num / num2) : 1.0);
		double num4 = 1.0;
		double num5 = 0.0;
		double num6 = 1.0;
		switch (anim)
		{
		case "pop":
			num4 = 0.5 + 0.5 * EaseOutBack(Clamp01(t / 0.22));
			num6 = Clamp01(t / 0.08);
			if (num3 < 1.0)
			{
				num4 *= 0.9 + 0.1 * num3;
				num6 *= num3;
			}
			break;
		case "fade":
			num6 = EaseOut(Clamp01(t / 0.18));
			if (num3 < 1.0)
			{
				num6 *= num3;
			}
			break;
		case "rise":
			num5 = 24.0 * (1.0 - EaseOutCubic(Clamp01(t / 0.25)));
			num6 = EaseOut(Clamp01(t / 0.18));
			if (num3 < 1.0)
			{
				num5 -= 8.0 * (1.0 - num3);
				num6 *= num3;
			}
			break;
		}
		return new FxKillSignKey(num4, num4, 0.0, 0.0, num5, Clamp01(num6 * opacity));
	}

	private static FxKillSignKey MotionPose(FxSignMotion m, double opacity, double t, double d)
	{
		double num = Math.Min(0.3, d / 3.0);
		double num2 = Math.Min(0.3, d / 3.0);
		double x = Clamp01(t / num);
		double num3 = d - t;
		double num4 = ((num3 < num2) ? Clamp01(num3 / num2) : 1.0);
		double num5 = 1.0;
		double num6 = 1.0;
		double num7 = 1.0;
		double num8 = 0.0;
		double num9 = 0.0;
		double num10 = 0.0;
		double num11 = 1.0;
		double amp = m.Amp;
		double num12 = Math.PI * 2.0 * m.Tempo * t;
		switch (m.In)
		{
		case "fade":
			num11 *= EaseOut(x);
			break;
		case "pop":
			num5 *= 0.4 + 0.6 * EaseOutBack(x);
			num11 *= Clamp01(t / 0.06);
			break;
		case "zoom":
			num5 *= 2.2 - 1.2 * EaseOutCubic(x);
			num11 *= EaseOut(x);
			break;
		case "slide":
			num9 -= 60.0 * (1.0 - EaseOutCubic(x));
			num11 *= EaseOut(x);
			break;
		case "drop":
			num10 -= 80.0 * (1.0 - EaseOutBounce(x));
			num11 *= Clamp01(t / 0.06);
			break;
		case "spin":
			num8 -= 180.0 * (1.0 - EaseOutCubic(x));
			num5 *= 0.5 + 0.5 * EaseOutCubic(x);
			num11 *= EaseOut(x);
			break;
		}
		switch (m.Loop)
		{
		case "pulse":
			num5 *= 1.0 + 0.15 * amp * Math.Sin(num12);
			break;
		case "spin":
			num8 += m.Spin * t;
			break;
		case "swing":
			num8 += 25.0 * amp * Math.Sin(num12);
			break;
		case "bob":
			num10 -= 10.0 * amp * Math.Sin(num12);
			break;
		case "shake":
			num9 += 6.0 * amp * Math.Sin(num12 * 3.7);
			num10 += 4.0 * amp * Math.Sin(num12 * 5.3);
			break;
		case "coin":
			num6 *= Math.Cos(num12);
			break;
		case "wobble":
			num6 *= 1.0 + 0.12 * amp * Math.Sin(num12);
			num7 *= 1.0 - 0.12 * amp * Math.Sin(num12);
			break;
		}
		if (num4 < 1.0)
		{
			switch (m.Out)
			{
			case "fade":
				num11 *= num4;
				break;
			case "shrink":
				num5 *= 0.3 + 0.7 * num4;
				num11 *= num4;
				break;
			case "zoom":
				num5 *= 1.0 + 0.8 * (1.0 - num4);
				num11 *= num4;
				break;
			case "rise":
				num10 -= 30.0 * (1.0 - num4);
				num11 *= num4;
				break;
			case "drop":
				num10 += 60.0 * (1.0 - num4) * (1.0 - num4);
				num11 *= num4;
				break;
			}
		}
		return new FxKillSignKey(num6 * num5, num7 * num5, num8, num9, num10, Clamp01(num11 * opacity));
	}

	private static double Clamp01(double x)
	{
		return Math.Clamp(x, 0.0, 1.0);
	}

	private static double EaseOutBack(double x)
	{
		return 1.0 + 2.70158 * Math.Pow(x - 1.0, 3.0) + 1.70158 * Math.Pow(x - 1.0, 2.0);
	}

	private static double EaseOut(double x)
	{
		return 1.0 - (1.0 - x) * (1.0 - x);
	}

	private static double EaseOutCubic(double x)
	{
		return 1.0 - Math.Pow(1.0 - x, 3.0);
	}

	private static double EaseOutBounce(double x)
	{
		if (x < 372.0 / 1023.0)
		{
			return 7.5625 * x * x;
		}
		if (x < 744.0 / 1023.0)
		{
			x -= 558.0 / 1023.0;
			return 7.5625 * x * x + 0.75;
		}
		if (x < 930.0 / 1023.0)
		{
			x -= 837.0 / 1023.0;
			return 7.5625 * x * x + 0.9375;
		}
		x -= 21.0 / 22.0;
		return 7.5625 * x * x + 63.0 / 64.0;
	}
}
