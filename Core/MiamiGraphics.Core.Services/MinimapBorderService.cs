using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MiamiGraphics.Core.Services;

public static class MinimapBorderService
{
	internal readonly record struct Seg(bool Curve, double Cx, double Cy, double X, double Y);

	internal sealed record Contour(int Band, double X0, double Y0, List<Seg> Segs);

	internal readonly record struct Band(double Off, double Thick, double Alpha);

	internal sealed record Geo(List<Band> Bands, List<Contour> Contours, double X0, double Y0, double X1, double Y1);

	public readonly record struct BarBox(double X, double Y, double W, double H);

	internal readonly record struct Mat(double A, double B, double C, double D, double E, double F);

	private abstract record FillDef;

	private sealed record SolidFill(byte R, byte G, byte B, byte A) : FillDef;

	private sealed record BitmapFill(int BitmapId, Mat M, bool Repeat = false) : FillDef;

	public const string BorderName = "mgBorderMC";

	public const string LowName = "mgLow";

	public const string HitName = "mgHit";

	public const string WantName = "mgWant";

	public const int Fps = 30;

	public const double BigK = 2.43;

	public static readonly (double X, double Y, double W, double H) SmallAnchor = (X: 6.0, Y: 8.0, W: 179.0, H: 114.0);

	public static readonly (double X, double Y, double W, double H) BigAnchor = (X: 36.25, Y: 6.5, W: 117.0, H: 123.0);

	private const string SmallExport = "HEALTH_ARMOUR_ABILITY_SMALL";

	private const string BigExport = "HEALTH_ARMOUR_ABILITY_BIG";

	public const int BakedBudgetPerMap = 307200;

	public const int MaxMarksPerSide = 200;

	private static readonly (double Sx, double Sy, double X, double Y) StockBigBar = (Sx: 0.6536, Sy: 0.4179, X: 36.25, Y: 4.0);

	public const int RampW = 256;

	public const int RampH = 16;

	public const int ConicN = 128;

	public const double ShimmerSweep = 0.45;

	public const double ShimmerAngle = 20.0;

	public static MinimapBorder? SmallOf(MinimapTweaks? t)
	{
		MinimapBorder minimapBorder = t?.Border;
		if ((object)minimapBorder == null || !minimapBorder.Enabled)
		{
			return null;
		}
		return minimapBorder.Normalize();
	}

	public static MinimapBorder? BigOf(MinimapTweaks? t)
	{
		if ((object)t == null)
		{
			return null;
		}
		string text = t.BorderBigMode ?? "same";
		if (!(text == "off"))
		{
			if (text == "own")
			{
				MinimapBorder borderBig = t.BorderBig;
				return ((object)borderBig != null && borderBig.Enabled) ? borderBig.Normalize() : null;
			}
			return SmallOf(t);
		}
		return null;
	}

	public static bool Requested(MinimapTweaks? t)
	{
		if ((object)SmallOf(t) == null)
		{
			return (object)BigOf(t) != null;
		}
		return true;
	}

	private static bool Reactive(MinimapBorder? b)
	{
		if ((object)b != null)
		{
			if (!b.LowHpPulse && !b.DamageFlash)
			{
				return b.WantedFlash;
			}
			return true;
		}
		return false;
	}

	public static bool ReactiveRequested(MinimapTweaks? t)
	{
		if (!Reactive(SmallOf(t)))
		{
			return Reactive(BigOf(t));
		}
		return true;
	}

	private static Contour RectC(int band, double x0, double y0, double x1, double y1)
	{
		return new Contour(band, x0, y0, new List<Seg>
		{
			new Seg(Curve: false, 0.0, 0.0, x1, y0),
			new Seg(Curve: false, 0.0, 0.0, x1, y1),
			new Seg(Curve: false, 0.0, 0.0, x0, y1),
			new Seg(Curve: false, 0.0, 0.0, x0, y0)
		});
	}

	private static void Arc(List<Seg> segs, double cx, double cy, double r, double a0, int dir)
	{
		double num = (double)dir * Math.PI / 4.0;
		double num2 = r / Math.Cos(Math.PI / 8.0);
		for (int i = 0; i < 2; i++)
		{
			double num3 = a0 + num * ((double)i + 0.5);
			double num4 = a0 + num * (double)(i + 1);
			segs.Add(new Seg(Curve: true, cx + num2 * Math.Cos(num3), cy + num2 * Math.Sin(num3), cx + r * Math.Cos(num4), cy + r * Math.Sin(num4)));
		}
	}

	private static Contour RoundRectC(int band, double x0, double y0, double x1, double y1, double r, bool cw)
	{
		if (r <= 1E-06)
		{
			if (cw)
			{
				return RectC(band, x0, y0, x1, y1);
			}
			return new Contour(band, x0, y0, new List<Seg>
			{
				new Seg(Curve: false, 0.0, 0.0, x0, y1),
				new Seg(Curve: false, 0.0, 0.0, x1, y1),
				new Seg(Curve: false, 0.0, 0.0, x1, y0),
				new Seg(Curve: false, 0.0, 0.0, x0, y0)
			});
		}
		List<Seg> list = new List<Seg>();
		if (cw)
		{
			list.Add(new Seg(Curve: false, 0.0, 0.0, x1 - r, y0));
			Arc(list, x1 - r, y0 + r, r, -Math.PI / 2.0, 1);
			list.Add(new Seg(Curve: false, 0.0, 0.0, x1, y1 - r));
			Arc(list, x1 - r, y1 - r, r, 0.0, 1);
			list.Add(new Seg(Curve: false, 0.0, 0.0, x0 + r, y1));
			Arc(list, x0 + r, y1 - r, r, Math.PI / 2.0, 1);
			list.Add(new Seg(Curve: false, 0.0, 0.0, x0, y0 + r));
			Arc(list, x0 + r, y0 + r, r, Math.PI, 1);
			return new Contour(band, x0 + r, y0, list);
		}
		Arc(list, x0 + r, y0 + r, r, -Math.PI / 2.0, -1);
		list.Add(new Seg(Curve: false, 0.0, 0.0, x0, y1 - r));
		Arc(list, x0 + r, y1 - r, r, Math.PI, -1);
		list.Add(new Seg(Curve: false, 0.0, 0.0, x1 - r, y1));
		Arc(list, x1 - r, y1 - r, r, Math.PI / 2.0, -1);
		list.Add(new Seg(Curve: false, 0.0, 0.0, x1, y0 + r));
		Arc(list, x1 - r, y0 + r, r, 0.0, -1);
		list.Add(new Seg(Curve: false, 0.0, 0.0, x0 + r, y0));
		return new Contour(band, x0 + r, y0, list);
	}

	private static Contour CircleC(int band, double cx, double cy, double r)
	{
		List<Seg> segs = new List<Seg>();
		Arc(segs, cx, cy, r, 0.0, 1);
		Arc(segs, cx, cy, r, Math.PI / 2.0, 1);
		Arc(segs, cx, cy, r, Math.PI, 1);
		Arc(segs, cx, cy, r, 4.71238898038469, 1);
		return new Contour(band, cx + r, cy, segs);
	}

	internal static List<Band> BandsOf(MinimapBorder b, double k)
	{
		double num = b.Width * k;
		double num2 = b.Offset * k;
		double num3 = b.Gap * k;
		string style = b.Style;
		if (!(style == "double"))
		{
			if (style == "soft")
			{
				double num4 = Math.Max(0.5 * k, 0.9 * num);
				return new List<Band>
				{
					new Band(num2, num, 1.0),
					new Band(num2 + num, num4, 0.45),
					new Band(num2 + num + num4, num4, 0.2),
					new Band(num2 + num + 2.0 * num4, num4, 0.08)
				};
			}
			return new List<Band>
			{
				new Band(num2, num, 1.0)
			};
		}
		return new List<Band>
		{
			new Band(num2, num, 1.0),
			new Band(num2 + num + num3, num, 1.0)
		};
	}

	internal static MinimapBorderSides EffectiveSides(MinimapBorder b, (double X, double Y, double W, double H) a, double k, IReadOnlyList<BarBox>? bars)
	{
		MinimapBorderSides minimapBorderSides = b.Sides ?? new MinimapBorderSides();
		if (!b.SkipUnderBar || bars == null || bars.Count == 0)
		{
			return minimapBorderSides;
		}
		double num = b.Offset * k;
		double num2 = b.Width * k;
		bool flag = Covered(horiz: true, a.X, a.X + a.W, a.Y - num - num2, a.Y - num);
		bool flag2 = Covered(horiz: true, a.X, a.X + a.W, a.Y + a.H + num, a.Y + a.H + num + num2);
		bool flag3 = Covered(horiz: false, a.Y, a.Y + a.H, a.X - num - num2, a.X - num);
		bool flag4 = Covered(horiz: false, a.Y, a.Y + a.H, a.X + a.W + num, a.X + a.W + num + num2);
		return new MinimapBorderSides(minimapBorderSides.Top && !flag, minimapBorderSides.Right && !flag4, minimapBorderSides.Bottom && !flag2, minimapBorderSides.Left && !flag3);
		bool Covered(bool horiz, double s0, double s1, double c0, double c1)
		{
			List<(double, double)> list = new List<(double, double)>();
			foreach (BarBox bar in bars)
			{
				double val = (horiz ? bar.Y : bar.X);
				if (!(Math.Min(horiz ? (bar.Y + bar.H) : (bar.X + bar.W), c1) - Math.Max(val, c0) <= 0.001))
				{
					double num3 = Math.Max(s0, horiz ? bar.X : bar.Y);
					double num4 = Math.Min(s1, horiz ? (bar.X + bar.W) : (bar.Y + bar.H));
					if (num4 > num3)
					{
						list.Add((num3, num4));
					}
				}
			}
			list.Sort();
			double num5 = 0.0;
			double num6 = double.NegativeInfinity;
			foreach (var item3 in list)
			{
				double item = item3.Item1;
				double item2 = item3.Item2;
				double num7 = Math.Max(item, num6);
				if (item2 > num7)
				{
					num5 += item2 - num7;
				}
				num6 = Math.Max(num6, item2);
			}
			return num5 > 0.5 * (s1 - s0);
		}
	}

	public static List<BarBox> SmallBarBoxes(MinimapTweaks t)
	{
		double num = Math.Clamp(t.BarScaleY ?? t.BarScale, 30.0, 200.0) / 100.0;
		double num2 = Math.Clamp(t.BarScale, 30.0, 200.0) / 100.0;
		double num3 = 6.0 * num;
		if (MinimapScriptTweaksService.BarSplitRequested(t))
		{
			return new List<BarBox>
			{
				Box(t.BarHpCx.Value, t.BarHpCy.Value, t.BarHpLen.Value, t.BarHpRot.GetValueOrDefault(), num3),
				Box(t.BarArCx.Value, t.BarArCy.Value, t.BarArLen.Value, t.BarArRot.GetValueOrDefault(), num3)
			};
		}
		double num4 = Math.Clamp(t.BarOffsetX, -200.0, 200.0);
		double num5 = Math.Clamp(t.BarOffsetY, -200.0, 200.0);
		return (t.BarPosition ?? "default").Trim().ToLowerInvariant() switch
		{
			"top" => new List<BarBox>
			{
				new BarBox(6.0 + num4, 3.5 + num5, 179.0 * num2, num3)
			}, 
			"left" => new List<BarBox>
			{
				new BarBox(10.0 - num3 + num4, 8.0 + num5, num3, 114.0 * num2)
			}, 
			"right" => new List<BarBox>
			{
				new BarBox(181.0 + num4, 8.0 + num5, num3, 114.0 * num2)
			}, 
			_ => new List<BarBox>
			{
				new BarBox(6.0 + num4, 126.0 + num5, 179.0 * num2, num3)
			}, 
		};
		static BarBox Box(double cx, double cy, double len, double rot, double th)
		{
			bool flag = Math.Abs((rot % 180.0 + 180.0) % 180.0 - 90.0) < 45.0;
			double num6 = (flag ? th : len);
			double num7 = (flag ? len : th);
			return new BarBox(cx - num6 / 2.0, cy - num7 / 2.0, num6, num7);
		}
	}

	public static BarBox BigBarBox(MinimapTweaks t, (double Sx, double Sy, double X, double Y) bb)
	{
		double num = Math.Clamp(t.BarBigScale ?? 100.0, 30.0, 200.0) / 100.0;
		double num2 = Math.Clamp(t.BarBigScaleY ?? 100.0, 30.0, 200.0) / 100.0;
		double num3 = bb.Sy * num2;
		double num4 = 6.0 * bb.Sy;
		double num5 = 6.0 * num3;
		double num6 = 179.0 * bb.Sx;
		(double X, double Y, double W, double H) bigAnchor = BigAnchor;
		double item = bigAnchor.X;
		double item2 = bigAnchor.Y;
		double item3 = bigAnchor.W;
		double item4 = bigAnchor.H;
		string barBigPosition = t.BarBigPosition;
		if ((barBigPosition == "left" || barBigPosition == "right") ? true : false)
		{
			double num7 = ((t.BarBigPosition == "left") ? (item + num5) : (item + item3));
			double num8 = item4 * num;
			double y = item2 + (item4 - num8) / 2.0;
			return new BarBox(num7 - num5, y, num5, num8);
		}
		bool flag = bb.Y > 60.0;
		double num9;
		if (t.BarBigPosition == "bottom" && !flag)
		{
			num9 = bb.Y + 125.5;
		}
		else
		{
			num9 = (((t.BarBigPosition == "top") & flag) ? (bb.Y - 121.75) : bb.Y);
		}
		double y2 = ((num9 <= 60.0) ? (num9 + num4 - num5) : num9);
		return new BarBox(bb.X + num6 * (1.0 - num) / 2.0, y2, num6 * num, num5);
	}

	private static (double Sx, double Sy, double X, double Y) BarPlacement(byte[] d, MgSwf.Tag container)
	{
		foreach (MgSwf.Tag item in MgSwf.Walk(d, container.BodyStart + 4, container.BodyEnd))
		{
			if (item.Code != 26)
			{
				continue;
			}
			MgSwf.Po2Info? po2Info = MgSwf.ParsePlaceObject2(d, item);
			if (po2Info.HasValue)
			{
				MgSwf.Po2Info valueOrDefault = po2Info.GetValueOrDefault();
				if (valueOrDefault.Name == "healthArmourMC" && (valueOrDefault.Flags & 4) != 0)
				{
					return (Sx: valueOrDefault.Matrix.A, Sy: valueOrDefault.Matrix.D, X: (double)valueOrDefault.Matrix.Tx / 20.0, Y: (double)valueOrDefault.Matrix.Ty / 20.0);
				}
			}
		}
		return StockBigBar;
	}

	internal static Geo Geometry(MinimapBorder b, (double X, double Y, double W, double H) a, double k, IReadOnlyList<BarBox>? bars = null)
	{
		MinimapBorderSides minimapBorderSides = EffectiveSides(b, a, k, bars);
		List<Band> list = BandsOf(b, k);
		List<Contour> res = new List<Contour>();
		double num = list.Max((Band x) => x.Off + x.Thick);
		_ = b.Width;
		double g = b.Gap * k;
		bool flag = minimapBorderSides.Top && minimapBorderSides.Right && minimapBorderSides.Bottom && minimapBorderSides.Left;
		double num2 = b.Radius * k;
		bool flag2 = (num2 > 1E-06) & flag;
		if (flag2)
		{
			bool flag3;
			switch (b.Style)
			{
			case "solid":
			case "double":
			case "soft":
				flag3 = true;
				break;
			default:
				flag3 = false;
				break;
			}
			flag2 = flag3;
		}
		bool flag4 = flag2;
		double num3 = list[0].Off + list[0].Thick;
		if (flag4)
		{
			num2 = Math.Min(num2, Math.Min(a.W, a.H) / 2.0 + num3);
		}
		int bi;
		for (bi = 0; bi < list.Count; bi++)
		{
			Band bd = list[bi];
			double num4 = a.X - bd.Off;
			double num5 = a.Y - bd.Off;
			double num6 = a.X + a.W + bd.Off;
			double num7 = a.Y + a.H + bd.Off;
			double num8 = num4 - bd.Thick;
			double num9 = num5 - bd.Thick;
			double num10 = num6 + bd.Thick;
			double num11 = num7 + bd.Thick;
			if (num6 - num4 < 1.0 || num7 - num5 < 1.0)
			{
				continue;
			}
			if (flag4)
			{
				double r = Math.Max(0.0, num2 + (bd.Off + bd.Thick) - num3);
				double r2 = Math.Max(0.0, num2 + bd.Off - num3);
				res.Add(RoundRectC(bi, num8, num9, num10, num11, r, cw: true));
				res.Add(RoundRectC(bi, num4, num5, num6, num7, r2, cw: false));
				continue;
			}
			double num12 = (minimapBorderSides.Left ? num8 : num4);
			double num13 = (minimapBorderSides.Right ? num10 : num6);
			switch (b.Style)
			{
			case "corners":
			{
				double num14 = Math.Min(b.CornerLength * Math.Min(num6 - num4, num7 - num5), Math.Min(num6 - num4, num7 - num5) / 2.0);
				if (minimapBorderSides.Top)
				{
					res.Add(RectC(bi, num12, num9, num4 + num14, num5));
					res.Add(RectC(bi, num6 - num14, num9, num13, num5));
				}
				if (minimapBorderSides.Bottom)
				{
					res.Add(RectC(bi, num12, num7, num4 + num14, num11));
					res.Add(RectC(bi, num6 - num14, num7, num13, num11));
				}
				if (minimapBorderSides.Left)
				{
					res.Add(RectC(bi, num8, num5, num4, num5 + num14));
					res.Add(RectC(bi, num8, num7 - num14, num4, num7));
				}
				if (minimapBorderSides.Right)
				{
					res.Add(RectC(bi, num6, num5, num10, num5 + num14));
					res.Add(RectC(bi, num6, num7 - num14, num10, num7));
				}
				break;
			}
			case "dashed":
			{
				double dash = b.Dash * k;
                void Split(bool horiz, double s0, double s1, double c0, double c1)
                {
                    double length = s1 - s0;
                    int count = Math.Clamp((int)Math.Round((length + g) / (dash + g), MidpointRounding.AwayFromZero), 1, 200);
                    double segment = (length - (count - 1) * g) / count;
                    if (segment <= 0.05) { count = 1; segment = length; }
                    for (int i = 0; i < count; i++) { double pos = s0 + i * (segment + g); res.Add(horiz ? RectC(bi, pos, c0, pos + segment, c1) : RectC(bi, c0, pos, c1, pos + segment)); }
                }
				if (minimapBorderSides.Top)
				{
					Split(horiz: true, num12, num13, num9, num5);
				}
				if (minimapBorderSides.Bottom)
				{
					Split(horiz: true, num12, num13, num7, num11);
				}
				if (minimapBorderSides.Left)
				{
					Split(horiz: false, num5, num7, num8, num4);
				}
				if (minimapBorderSides.Right)
				{
					Split(horiz: false, num5, num7, num6, num10);
				}
				break;
			}
			case "dotted":
			{
				double rad = bd.Thick / 2.0;
                void Dots(bool horiz, double s0, double s1, double c, bool dropFirst, bool dropLast)
                {
                    double length = s1 - s0;
                    int count = Math.Clamp((int)Math.Round(length / (bd.Thick + g), MidpointRounding.AwayFromZero) + 1, 2, 200);
                    double step = length / (count - 1);
                    for (int i = 0; i < count; i++) if (!(i == 0 && dropFirst) && !(i == count - 1 && dropLast)) { double pos = s0 + i * step; res.Add(horiz ? CircleC(bi, pos, c, rad) : CircleC(bi, c, pos, rad)); }
                }
				double s = (minimapBorderSides.Left ? num8 : num4) + rad;
				double s2 = (minimapBorderSides.Right ? num10 : num6) - rad;
				double s3 = (minimapBorderSides.Top ? num9 : num5) + rad;
				double s4 = (minimapBorderSides.Bottom ? num11 : num7) - rad;
				if (minimapBorderSides.Top)
				{
					Dots(horiz: true, s, s2, num9 + rad, dropFirst: false, dropLast: false);
				}
				if (minimapBorderSides.Bottom)
				{
					Dots(horiz: true, s, s2, num7 + rad, dropFirst: false, dropLast: false);
				}
				if (minimapBorderSides.Left)
				{
					Dots(horiz: false, s3, s4, num8 + rad, minimapBorderSides.Top, minimapBorderSides.Bottom);
				}
				if (minimapBorderSides.Right)
				{
					Dots(horiz: false, s3, s4, num6 + rad, minimapBorderSides.Top, minimapBorderSides.Bottom);
				}
				break;
			}
			default:
				if (minimapBorderSides.Top)
				{
					res.Add(RectC(bi, num12, num9, num13, num5));
				}
				if (minimapBorderSides.Bottom)
				{
					res.Add(RectC(bi, num12, num7, num13, num11));
				}
				if (minimapBorderSides.Left)
				{
					res.Add(RectC(bi, num8, num5, num4, num7));
				}
				if (minimapBorderSides.Right)
				{
					res.Add(RectC(bi, num6, num5, num10, num7));
				}
				break;
			}
		}
		return new Geo(list, res, a.X - num, a.Y - num, a.X + a.W + num, a.Y + a.H + num);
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
			if (text.Length != 6 || !int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
			{
				return null;
			}
			return ((double)((result >> 16) & 0xFF) / 255.0, (double)((result >> 8) & 0xFF) / 255.0, (double)(result & 0xFF) / 255.0);
		}
	}

	private static (double R, double G, double B) Hsv(double h, double s, double v)
	{
		h = (h - Math.Floor(h)) * 6.0;
		int num = (int)Math.Floor(h) % 6;
		double num2 = h - Math.Floor(h);
		double num3 = v * (1.0 - s);
		double num4 = v * (1.0 - s * num2);
		double num5 = v * (1.0 - s * (1.0 - num2));
		return num switch
		{
			0 => (R: v, G: num5, B: num3), 
			1 => (R: num4, G: v, B: num3), 
			2 => (R: num3, G: v, B: num5), 
			3 => (R: num3, G: num4, B: v), 
			4 => (R: num5, G: num3, B: v), 
			_ => (R: v, G: num3, B: num4), 
		};
	}

	internal static List<(double R, double G, double B)> Stops(MinimapBorder b, bool loop)
	{
		(double, double, double) item = Rgb(b.Color, "#FFFFFF");
		(double, double, double) item2 = Rgb(b.Color2, "#3D7BFF");
		List<(double, double, double)> list = new List<(double, double, double)> { item, item2 };
		if (b.Color3 != null)
		{
			list.Add(Rgb(b.Color3, "#FFFFFF"));
		}
		if (loop)
		{
			list.Add(item);
		}
		return list;
	}

	internal static (double R, double G, double B) RampColor(MinimapBorder b, bool loop, double u)
	{
		if (b.Fill == "rainbow")
		{
			return Hsv(loop ? u : (u * 0.85), 0.85, 1.0);
		}
		List<(double, double, double)> list = Stops(b, loop);
		double num = u * (double)(list.Count - 1);
		int num2 = Math.Min(list.Count - 2, (int)Math.Floor(num));
		double num3 = num - (double)num2;
		(double, double, double) tuple = list[num2];
		(double, double, double) tuple2 = list[num2 + 1];
		(double, double, double) tuple3 = tuple;
		return (R: tuple3.Item1 + (tuple2.Item1 - tuple3.Item1) * num3, G: tuple3.Item2 + (tuple2.Item2 - tuple3.Item2) * num3, B: tuple3.Item3 + (tuple2.Item3 - tuple3.Item3) * num3);
	}

	internal static byte[] Ramp(MinimapBorder b, bool loop, double alpha)
	{
		int num = (loop ? 512 : 256);
		byte[] array = new byte[num * 16 * 4];
		for (int i = 0; i < num; i++)
		{
			(double R, double G, double B) tuple = RampColor(b, loop, ((double)(i % 256) + 0.5) / 256.0);
			double item = tuple.R;
			double item2 = tuple.G;
			double item3 = tuple.B;
			for (int j = 0; j < 16; j++)
			{
				int num2 = (j * num + i) * 4;
				array[num2] = B8(item);
				array[num2 + 1] = B8(item2);
				array[num2 + 2] = B8(item3);
				array[num2 + 3] = B8(alpha);
			}
		}
		return array;
	}

	private static byte B8(double v)
	{
		return (byte)Math.Round(Math.Clamp(v, 0.0, 1.0) * 255.0, MidpointRounding.AwayFromZero);
	}

	internal static byte[] ShimmerBitmap((double R, double G, double B) c)
	{
		byte[] array = new byte[16384];
		for (int i = 0; i < 256; i++)
		{
			double num = (((double)i + 0.5) / 256.0 - 0.5) / 0.035;
			for (int j = 0; j < 16; j++)
			{
				int num2 = (j * 256 + i) * 4;
				array[num2] = B8(c.R);
				array[num2 + 1] = B8(c.G);
				array[num2 + 2] = B8(c.B);
				array[num2 + 3] = B8(0.9 * Math.Exp((0.0 - num) * num));
			}
		}
		return array;
	}

	internal static byte[] ConicBitmap((double R, double G, double B) c)
	{
		byte[] array = new byte[65536];
		for (int i = 0; i < 128; i++)
		{
			for (int j = 0; j < 128; j++)
			{
				double num = Math.Atan2((double)i + 0.5 - 64.0, (double)j + 0.5 - 64.0);
				if (num < 0.0)
				{
					num += Math.PI * 2.0;
				}
				int num2 = (i * 128 + j) * 4;
				array[num2] = B8(c.R);
				array[num2 + 1] = B8(c.G);
				array[num2 + 2] = B8(c.B);
				array[num2 + 3] = B8(ConicAlpha(num));
			}
		}
		return array;
	}

	internal static double ConicAlpha(double ph)
	{
		if (ph < 0.12)
		{
			return 1.0 - ph / 0.12;
		}
		double num = Math.PI * 2.0 - ph;
		if (!(num < 1.75))
		{
			return 0.0;
		}
		return Math.Pow(1.0 - num / 1.75, 1.5);
	}

	internal static (double Span, double Diag, double Cx, double Cy, double Ux, double Uy) Axis(Geo g, double angleDeg)
	{
		double num = angleDeg * Math.PI / 180.0;
		double num2 = Math.Cos(num);
		double num3 = Math.Sin(num);
		double num4 = g.X1 - g.X0;
		double num5 = g.Y1 - g.Y0;
		return (Span: Math.Abs(num2) * num4 + Math.Abs(num3) * num5, Diag: (Math.Abs(num3) * num4 + Math.Abs(num2) * num5) * 1.5 + 8.0, Cx: (g.X0 + g.X1) / 2.0, Cy: (g.Y0 + g.Y1) / 2.0, Ux: num2, Uy: num3);
	}

	internal static Mat LinearMat(double cx, double cy, double ux, double uy, double len, double pos, double diag)
	{
		double num = len / 256.0;
		double num2 = diag / 16.0;
		double num3 = 0.0 - uy;
		double num4 = cx + ux * pos;
		double num5 = cy + uy * pos;
		return new Mat(ux * num, uy * num, num3 * num2, ux * num2, num4 - num3 * diag / 2.0, num5 - ux * diag / 2.0);
	}

	internal static Mat GradientMat(Geo g, double angle)
	{
		(double, double, double, double, double, double) tuple = Axis(g, angle);
		double num = tuple.Item1 * 1.02;
		return LinearMat(tuple.Item3, tuple.Item4, tuple.Item5, tuple.Item6, num, (0.0 - num) / 2.0, tuple.Item2);
	}

	public static double Cycle(string anim, double speed)
	{
		return anim switch
		{
			"pulse" => 1.2, 
			"breathe" => 2.6, 
			"blink" => 1.0, 
			"flow" => 3.0, 
			"shimmer" => 4.0, 
			"runner" => 3.2, 
			_ => 1.0, 
		} / Math.Clamp(speed, 0.25, 3.0);
	}

	public static int FrameCount(string anim, double speed)
	{
		return Math.Clamp((int)Math.Round(Cycle(anim, speed) * 30.0, MidpointRounding.AwayFromZero), 4, 240);
	}

	public static double AlphaAt(string anim, double t)
	{
		return anim switch
		{
			"pulse" => 0.45 + 0.55 * (0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * t)), 
			"breathe" => 0.35 + 0.65 * (0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * t)), 
			"blink" => (t < 0.7) ? 1.0 : 0.2, 
			_ => 1.0, 
		};
	}

	public static double? ShimmerPos(double t)
	{
		if (!(t < 0.45))
		{
			return null;
		}
		return -0.4 + 1.8 * t / 0.45;
	}

	internal static Mat ShimmerMat(Geo g, double t)
	{
		(double, double, double, double, double, double) tuple = Axis(g, 20.0);
		double num = tuple.Item1 * 3.0;
		double num2 = ShimmerPos(t) ?? (-1.5);
		double num3 = (0.0 - tuple.Item1) / 2.0 + num2 * tuple.Item1;
		return LinearMat(tuple.Item3, tuple.Item4, tuple.Item5, tuple.Item6, num, num3 - num / 2.0, tuple.Item2);
	}

	internal static Mat FlowMat(Geo g, double angle, double t)
	{
		(double, double, double, double, double, double) tuple = Axis(g, angle);
		return LinearMat(tuple.Item3, tuple.Item4, tuple.Item5, tuple.Item6, tuple.Item1, (0.0 - tuple.Item1) / 2.0 - tuple.Item1 + tuple.Item1 * t, tuple.Item2);
	}

	internal static Mat RunnerMat(Geo g, double t)
	{
		double num = g.X1 - g.X0;
		double num2 = g.Y1 - g.Y0;
		double num3 = (Math.Sqrt(num * num + num2 * num2) + 2.0) / 128.0;
		double num4 = Math.PI * 2.0 * t;
		double num5 = Math.Cos(num4) * num3;
		double num6 = Math.Sin(num4) * num3;
		double num7 = (g.X0 + g.X1) / 2.0;
		double num8 = (g.Y0 + g.Y1) / 2.0;
		double num9 = 64.0;
		return new Mat(num5, num6, 0.0 - num6, num5, num7 - (num5 * num9 - num6 * num9), num8 - (num6 * num9 + num5 * num9));
	}

	private static int Tw(double units)
	{
		return (int)Math.Round(units * 20.0, MidpointRounding.AwayFromZero);
	}

	private static int Fx(double v)
	{
		return (int)Math.Round(v * 65536.0, MidpointRounding.AwayFromZero);
	}

	private static void WriteMatrixFull(MgSwf.BitWriter bw, Mat m)
	{
		int num = Fx(m.A * 20.0);
		int num2 = Fx(m.D * 20.0);
		int num3 = Fx(m.B * 20.0);
		int num4 = Fx(m.C * 20.0);
		bw.WriteBits(1, 1);
		int num5 = Math.Max(MgSwf.SignedBits(num), MgSwf.SignedBits(num2));
		bw.WriteBits(num5, 5);
		bw.WriteBits(num, num5);
		bw.WriteBits(num2, num5);
		bw.WriteBits(1, 1);
		int num6 = Math.Max(MgSwf.SignedBits(num3), MgSwf.SignedBits(num4));
		bw.WriteBits(num6, 5);
		bw.WriteBits(num3, num6);
		bw.WriteBits(num4, num6);
		int num7 = Tw(m.E);
		int num8 = Tw(m.F);
		int num9 = Math.Max(MgSwf.SignedBits(num7), MgSwf.SignedBits(num8));
		bw.WriteBits(num9, 5);
		bw.WriteBits(num7, num9);
		bw.WriteBits(num8, num9);
		bw.Align();
	}

	private static void Straight(MgSwf.BitWriter bw, int dx, int dy)
	{
		bw.WriteBits(1, 1);
		bw.WriteBits(1, 1);
		int num = Math.Max(MgSwf.SignedBits(dx), Math.Max(MgSwf.SignedBits(dy), 2));
		bw.WriteBits(num - 2, 4);
		bool flag = dx != 0 && dy != 0;
		bw.WriteBits(flag ? 1 : 0, 1);
		if (flag)
		{
			bw.WriteBits(dx, num);
			bw.WriteBits(dy, num);
		}
		else
		{
			bw.WriteBits((dx == 0) ? 1 : 0, 1);
			bw.WriteBits((dx == 0) ? dy : dx, num);
		}
	}

	private static void Curved(MgSwf.BitWriter bw, int cdx, int cdy, int adx, int ady)
	{
		bw.WriteBits(1, 1);
		bw.WriteBits(0, 1);
		int num = new int[5] { cdx, cdy, adx, ady, 0 }.Select(MgSwf.SignedBits).Max();
		bw.WriteBits(num - 2, 4);
		bw.WriteBits(cdx, num);
		bw.WriteBits(cdy, num);
		bw.WriteBits(adx, num);
		bw.WriteBits(ady, num);
	}

	private static byte[] Shape3(int id, IReadOnlyList<Contour> contours, IReadOnlyList<FillDef> fills, int[]? fillOfBand)
	{
		int minX = int.MaxValue;
		int minY = int.MaxValue;
		int maxX = int.MinValue;
		int maxY = int.MinValue;
		foreach (Contour contour in contours)
		{
			Touch(contour.X0, contour.Y0);
			foreach (Seg seg in contour.Segs)
			{
				if (seg.Curve)
				{
					Touch(seg.Cx, seg.Cy);
				}
				Touch(seg.X, seg.Y);
			}
		}
		if (minX > maxX)
		{
			minX = (minY = 0);
			maxX = (maxY = 20);
		}
		minX -= 2;
		minY -= 2;
		maxX += 2;
		maxY += 2;
		MgSwf.BitWriter bitWriter = new MgSwf.BitWriter();
		int num = new int[4] { minX, maxX, minY, maxY }.Select(MgSwf.SignedBits).Max();
		bitWriter.WriteBits(num, 5);
		bitWriter.WriteBits(minX, num);
		bitWriter.WriteBits(maxX, num);
		bitWriter.WriteBits(minY, num);
		bitWriter.WriteBits(maxY, num);
		bitWriter.Align();
		bitWriter.WriteByte((byte)fills.Count);
		foreach (FillDef fill in fills)
		{
			if (fill is SolidFill solidFill)
			{
				bitWriter.WriteByte(0);
				bitWriter.WriteByte(solidFill.R);
				bitWriter.WriteByte(solidFill.G);
				bitWriter.WriteByte(solidFill.B);
				bitWriter.WriteByte(solidFill.A);
			}
			else if (fill is BitmapFill bitmapFill)
			{
				bitWriter.WriteByte((byte)(bitmapFill.Repeat ? 64u : 65u));
				bitWriter.WriteUInt16((ushort)bitmapFill.BitmapId);
				WriteMatrixFull(bitWriter, bitmapFill.M);
			}
		}
		bitWriter.WriteByte(0);
		int i;
		for (i = 1; 1 << i <= fills.Count; i++)
		{
		}
		bitWriter.WriteBits(i, 4);
		bitWriter.WriteBits(0, 4);
		foreach (Contour contour2 in contours)
		{
			int value = ((fillOfBand == null) ? 1 : fillOfBand[Math.Min(contour2.Band, fillOfBand.Length - 1)]);
			int num2 = Tw(contour2.X0);
			int num3 = Tw(contour2.Y0);
			bitWriter.WriteBits(0, 1);
			bitWriter.WriteBits(5, 5);
			int num4 = Math.Max(MgSwf.SignedBits(num2), MgSwf.SignedBits(num3));
			bitWriter.WriteBits(num4, 5);
			bitWriter.WriteBits(num2, num4);
			bitWriter.WriteBits(num3, num4);
			bitWriter.WriteBits(value, i);
			foreach (Seg seg2 in contour2.Segs)
			{
				int num5 = Tw(seg2.X);
				int num6 = Tw(seg2.Y);
				if (seg2.Curve)
				{
					int num7 = Tw(seg2.Cx);
					int num8 = Tw(seg2.Cy);
					if ((num7 == num2 && num8 == num3) || (num7 == num5 && num8 == num6))
					{
						if (num5 != num2 || num6 != num3)
						{
							Straight(bitWriter, num5 - num2, num6 - num3);
						}
					}
					else
					{
						Curved(bitWriter, num7 - num2, num8 - num3, num5 - num7, num6 - num8);
					}
				}
				else if (num5 != num2 || num6 != num3)
				{
					Straight(bitWriter, num5 - num2, num6 - num3);
				}
				num2 = num5;
				num3 = num6;
			}
		}
		bitWriter.WriteBits(0, 6);
		bitWriter.Align();
		byte[] array = bitWriter.ToArray();
		byte[] array2 = new byte[array.Length + 2];
		BitConverter.GetBytes((ushort)id).CopyTo(array2, 0);
		array.CopyTo(array2, 2);
		return Tag(32, array2);
		void Touch(double x, double y)
		{
			int val = Tw(x);
			int val2 = Tw(y);
			minX = Math.Min(minX, val);
			minY = Math.Min(minY, val2);
			maxX = Math.Max(maxX, val);
			maxY = Math.Max(maxY, val2);
		}
	}

	private static byte[] Tag(int code, byte[] body)
	{
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(MgSwf.TagHeader(code, body.Length));
		memoryStream.Write(body);
		return memoryStream.ToArray();
	}

	private static void WriteCx(MgSwf.BitWriter bw, int[] cx)
	{
		bool flag = cx[4] != 0 || cx[5] != 0 || cx[6] != 0 || cx[7] != 0;
		int num = Math.Max(2, cx.Take(flag ? 8 : 4).Select(MgSwf.SignedBits).Max());
		bw.WriteBits(flag ? 1 : 0, 1);
		bw.WriteBits(1, 1);
		bw.WriteBits(num, 4);
		for (int i = 0; i < 4; i++)
		{
			bw.WriteBits(cx[i], num);
		}
		if (flag)
		{
			for (int j = 4; j < 8; j++)
			{
				bw.WriteBits(cx[j], num);
			}
		}
		bw.Align();
	}

	private static byte[] Po2(int depth, int charId, (double X, double Y)? at, int[]? cx, string? name, bool replace = false)
	{
		MgSwf.BitWriter bitWriter = new MgSwf.BitWriter();
		bool num = (charId < 0) | replace;
		bool flag = charId >= 0;
		int num2 = (int)((num ? 1u : 0u) | (uint)(flag ? 2 : 0) | (uint)(at.HasValue ? 4 : 0) | (uint)((cx != null) ? 8 : 0)) | ((name != null) ? 32 : 0);
		bitWriter.WriteByte((byte)num2);
		bitWriter.WriteUInt16((ushort)depth);
		if (flag)
		{
			bitWriter.WriteUInt16((ushort)charId);
		}
		if (at.HasValue)
		{
			(double, double) valueOrDefault = at.GetValueOrDefault();
			bitWriter.WriteBits(0, 1);
			bitWriter.WriteBits(0, 1);
			int num3 = Tw(valueOrDefault.Item1);
			int num4 = Tw(valueOrDefault.Item2);
			int num5 = Math.Max(MgSwf.SignedBits(num3), MgSwf.SignedBits(num4));
			bitWriter.WriteBits(num5, 5);
			bitWriter.WriteBits(num3, num5);
			bitWriter.WriteBits(num4, num5);
			bitWriter.Align();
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

	private static byte[] Po2Clip(int depth, int charId, int clipDepth)
	{
		byte[] array = new byte[7] { 66, 0, 0, 0, 0, 0, 0 };
		BitConverter.GetBytes((ushort)depth).CopyTo(array, 1);
		BitConverter.GetBytes((ushort)charId).CopyTo(array, 3);
		BitConverter.GetBytes((ushort)clipDepth).CopyTo(array, 5);
		return Tag(26, array);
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

	private static int[] Alpha(double a)
	{
		int[] array = new int[8] { 256, 256, 256, 0, 0, 0, 0, 0 };
		array[3] = (int)Math.Round(Math.Clamp(a, 0.0, 1.0) * 256.0);
		return array;
	}

	private static int[] Tint((double R, double G, double B) c, double a)
	{
		return new int[8]
		{
			(int)Math.Round(c.R * 256.0),
			(int)Math.Round(c.G * 256.0),
			(int)Math.Round(c.B * 256.0),
			(int)Math.Round(Math.Clamp(a, 0.0, 1.0) * 256.0),
			0,
			0,
			0,
			0
		};
	}

	private static int BakedSprite(MemoryStream defs, ref int nextId, int n, Func<int, int?> shapeOf)
	{
		List<List<byte[]>> list = new List<List<byte[]>>();
		int num = -1;
		bool flag = false;
		for (int i = 0; i < n; i++)
		{
			List<byte[]> list2 = new List<byte[]>();
			int? num2 = shapeOf(i);
			if (num2.HasValue)
			{
				int valueOrDefault = num2.GetValueOrDefault();
				if (num < 0)
				{
					list2.Add(Po2(1, valueOrDefault, null, null, null));
				}
				else if (valueOrDefault != num || !flag)
				{
					list2.Add(Po2(1, valueOrDefault, null, flag ? null : Alpha(1.0), null, replace: true));
				}
				num = valueOrDefault;
				flag = true;
			}
			else if ((num >= 0) & flag)
			{
				list2.Add(Po2(1, -1, null, Alpha(0.0), null));
				flag = false;
			}
			else if (num < 0)
			{
				int num3 = Enumerable.Range(0, n).Select(shapeOf).FirstOrDefault((int? x) => x.HasValue) ?? (-1);
				if (num3 >= 0)
				{
					list2.Add(Po2(1, num3, null, Alpha(0.0), null));
					num = num3;
					flag = false;
				}
			}
			list.Add(list2);
		}
		int num4 = nextId++;
		defs.Write(Sprite(num4, list));
		return num4;
	}

	private static int BuildBorder(MemoryStream defs, MinimapBorder b, (double X, double Y, double W, double H) anchor, double k, IReadOnlyList<BarBox>? bars, MinimapTweaks t, ref int nextIdRef, out int bytesBaked, out bool masked)
	{
		bytesBaked = 0;
		masked = false;
		int baked = 0;
		int nextId = nextIdRef;
		Geo g = Geometry(b, anchor, k, bars);
		if (g.Contours.Count == 0)
		{
			return -1;
		}
		int count = g.Bands.Count;
		int[] fillOfBand = Enumerable.Range(1, count).ToArray();
		List<Contour> list = g.Contours.Where((Contour contour) => contour.Band == 0).ToList();
		(double, double, double) c = (1.0, 1.0, 1.0);
		List<byte[]> list2 = new List<byte[]>();
		if (b.Shadow)
		{
			int charId = SolidShape((R: 0.0, G: 0.0, B: 0.0));
			list2.Add(Po2(1, charId, (0.7 * k, 0.7 * k), Alpha(0.5), null));
		}
		int num;
		List<int> bmpIds;
		int n;
		if (b.Fill == "flat")
		{
			(double, double, double) c2 = Rgb(b.Color, "#FFFFFF");
			num = SolidShape(c2);
		}
		else if (b.Anim == "flow")
		{
			bmpIds = g.Bands.Select((Band x) =>
			{
				int num24 = nextId++;
				defs.Write(MinimapHitBitmapService.BuildDefineBitsLossless2(num24, 512, 16, Ramp(b, loop: true, x.Alpha)));
				return num24;
			}).ToList();
			n = FrameCount("flow", b.AnimSpeed);
			if ((long)Shape3(0, g.Contours, FillsAt(0), fillOfBand).Length * (long)n <= 307200)
			{
				int[] shapes = new int[n];
				for (int num2 = 0; num2 < n; num2++)
				{
					int num3 = nextId;
					nextId = num3 + 1;
					int num4 = num3;
					byte[] array = Shape3(num4, g.Contours, FillsAt(num2), fillOfBand);
					baked += array.Length;
					defs.Write(array);
					shapes[num2] = num4;
				}
				num = BakedSprite(defs, ref nextId, n, (int i) => shapes[i]);
			}
			else
			{
				masked = true;
				List<byte[]> list3 = new List<byte[]>();
				for (int num5 = 0; num5 < count; num5++)
				{
					int band = num5;
					int bitmapId = bmpIds[num5];
					List<Contour> list4 = g.Contours.Where((Contour contour) => contour.Band == band).ToList();
					if (list4.Count != 0)
					{
						int charId2 = Masked(list4, bitmapId, (int i) => FlowMat(g, b.Angle, (double)i / (double)n), n);
						list3.Add(Po2(list3.Count + 1, charId2, null, null, null));
					}
				}
				int num3 = nextId;
				nextId = num3 + 1;
				num = num3;
				defs.Write(Sprite(num, new List<List<byte[]>> { list3 }));
			}
		}
		else
		{
			Mat m = GradientMat(g, b.Angle);
			List<FillDef> fills = ((IEnumerable<Band>)g.Bands).Select((Func<Band, FillDef>)((Band x) =>
			{
				int num24 = nextId;
				nextId = num24 + 1;
				int num25 = num24;
				defs.Write(MinimapHitBitmapService.BuildDefineBitsLossless2(num25, 256, 16, Ramp(b, loop: false, x.Alpha)));
				return new BitmapFill(num25, m);
			})).ToList();
			int num3 = nextId;
			nextId = num3 + 1;
			num = num3;
			defs.Write(Shape3(num, g.Contours, fills, fillOfBand));
		}
		list2.Add(Po2(2, num, null, null, null));
		int num6 = nextId++;
		defs.Write(Sprite(num6, new List<List<byte[]>> { list2 }));
		int num7 = num6;
		bool flag;
		switch (b.Anim)
		{
		case "pulse":
		case "breathe":
		case "blink":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			int num8 = FrameCount(b.Anim, b.AnimSpeed);
			List<List<byte[]>> list5 = new List<List<byte[]>>();
			int num9 = -1;
			for (int num10 = 0; num10 < num8; num10++)
			{
				int num11 = (int)Math.Round(AlphaAt(b.Anim, (double)num10 / (double)num8) * 256.0);
				int[] array2 = new int[8] { 256, 256, 256, 0, 0, 0, 0, 0 };
				array2[3] = num11;
				int[] cx = array2;
				List<byte[]> list6 = new List<byte[]>();
				if (num10 == 0)
				{
					list6.Add(Po2(1, num6, null, cx, null));
				}
				else if (num11 != num9)
				{
					list6.Add(Po2(1, -1, null, cx, null));
				}
				list5.Add(list6);
				num9 = num11;
			}
			num7 = nextId++;
			defs.Write(Sprite(num7, list5));
		}
		List<byte[]> list7 = new List<byte[]>();
		list7.Add(Po2(1, num7, null, (b.Opacity < 100) ? Alpha((double)b.Opacity / 100.0) : null, "mgBase"));
		string anim = b.Anim;
		int n2;
		bool shimmer;
		if ((anim == "shimmer" || anim == "runner") ? true : false)
		{
			(double, double, double) c3 = Rgb(b.AnimColor, "#FFFFFF");
			int num3 = nextId;
			nextId = num3 + 1;
			int num12 = num3;
			if (b.Anim == "shimmer")
			{
				defs.Write(MinimapHitBitmapService.BuildDefineBitsLossless2(num12, 256, 16, ShimmerBitmap(c3)));
			}
			else
			{
				defs.Write(MinimapHitBitmapService.BuildDefineBitsLossless2(num12, 128, 128, ConicBitmap(c3)));
			}
			n2 = FrameCount(b.Anim, b.AnimSpeed);
			shimmer = b.Anim == "shimmer";
			int num13 = Enumerable.Range(0, n2).Count((int i) => MatAt(i).HasValue);
			int charId3;
			if ((long)Shape3(0, list, new FillDef[1]
			{
				new BitmapFill(num12, MatAt(0) ?? RunnerMat(g, 0.0))
			}, null).Length * (long)num13 <= 307200)
			{
				int?[] shapes2 = new int?[n2];
				for (int num14 = 0; num14 < n2; num14++)
				{
					Mat? mat = MatAt(num14);
					if (mat.HasValue)
					{
						Mat valueOrDefault = mat.GetValueOrDefault();
						num3 = nextId;
						nextId = num3 + 1;
						int num15 = num3;
						byte[] array3 = Shape3(num15, list, new FillDef[1]
						{
							new BitmapFill(num12, valueOrDefault)
						}, null);
						baked += array3.Length;
						defs.Write(array3);
						shapes2[num14] = num15;
					}
				}
				charId3 = BakedSprite(defs, ref nextId, n2, (int i) => shapes2[i]);
			}
			else
			{
				masked = true;
				charId3 = Masked(list, num12, MatAt, n2);
			}
			list7.Add(Po2(2, charId3, null, null, "mgGlint"));
		}
		if (b.LowHpPulse)
		{
			(double, double, double) c4 = Rgb(b.LowHpColor ?? t.LowHpColor, "#E03232");
			int charId4 = SolidShape(c4);
			int num16 = (int)Math.Round(27.0);
			List<List<byte[]>> list8 = new List<List<byte[]>>();
			for (int num17 = 0; num17 < num16; num17++)
			{
				double a = 0.25 + 0.75 * (0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * (double)num17 / (double)num16));
				list8.Add(new List<byte[]> { (num17 == 0) ? Po2(1, charId4, null, Alpha(a), null) : Po2(1, -1, null, Alpha(a), null) });
			}
			int num18 = nextId++;
			defs.Write(Sprite(num18, list8));
			list7.Add(Po2(3, num18, null, Alpha(0.0), "mgLow"));
		}
		if (b.WantedFlash)
		{
			int charId5 = SolidShape(c);
			int num19 = 24;
			List<List<byte[]>> list9 = new List<List<byte[]>>();
			for (int num20 = 0; num20 < num19; num20++)
			{
				List<byte[]> list10 = new List<byte[]>();
				int[] array4 = num20 switch
				{
					0 => Tint((R: 1.0, G: 0.13, B: 0.15), 0.9), 
					6 => Tint((R: 1.0, G: 0.13, B: 0.15), 0.0), 
					12 => Tint((R: 0.15, G: 0.4, B: 1.0), 0.9), 
					18 => Tint((R: 0.15, G: 0.4, B: 1.0), 0.0), 
					_ => null, 
				};
				if (num20 == 0)
				{
					list10.Add(Po2(1, charId5, null, array4, null));
				}
				else if (array4 != null)
				{
					list10.Add(Po2(1, -1, null, array4, null));
				}
				list9.Add(list10);
			}
			int num21 = nextId++;
			defs.Write(Sprite(num21, list9));
			list7.Add(Po2(4, num21, null, Alpha(0.0), "mgWant"));
		}
		if (b.DamageFlash)
		{
			int charId6 = SolidShape(c);
			int num22 = nextId++;
			defs.Write(Sprite(num22, new List<List<byte[]>>
			{
				new List<byte[]> { Po2(1, charId6, null, null, null) }
			}));
			list7.Add(Po2(5, num22, null, Alpha(0.0), "mgHit"));
		}
		int num23 = nextId++;
		defs.Write(Sprite(num23, new List<List<byte[]>> { list7 }));
		nextIdRef = nextId;
		bytesBaked = baked;
		return num23;
		List<FillDef> FillsAt(int i)
		{
			Mat m2 = FlowMat(g, b.Angle, (double)i / (double)n);
			return ((IEnumerable<int>)bmpIds).Select((Func<int, FillDef>)((int id) => new BitmapFill(id, m2))).ToList();
		}
		int Masked(IReadOnlyList<Contour> mask, int bitmapId2, Func<int, Mat?> matOf, int num25)
		{
			int num24 = nextId++;
			defs.Write(Shape3(num24, mask, new FillDef[1]
			{
				new SolidFill(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue)
			}, null));
			List<Contour> contours = new List<Contour> { RectC(0, g.X0 - 1.0, g.Y0 - 1.0, g.X1 + 1.0, g.Y1 + 1.0) };
			int?[] frameShapes = new int?[num25];
			for (int i = 0; i < num25; i++)
			{
				Mat? mat2 = matOf(i);
				if (mat2.HasValue)
				{
					Mat valueOrDefault2 = mat2.GetValueOrDefault();
					int num26 = nextId++;
					byte[] array5 = Shape3(num26, contours, new FillDef[1]
					{
						new BitmapFill(bitmapId2, valueOrDefault2)
					}, null);
					baked += array5.Length;
					defs.Write(array5);
					frameShapes[i] = num26;
				}
			}
			int charId7 = BakedSprite(defs, ref nextId, num25, (int num28) => frameShapes[num28]);
			int num27 = nextId++;
			defs.Write(Sprite(num27, new List<List<byte[]>>
			{
				new List<byte[]>
				{
					Po2Clip(1, num24, 2),
					Po2(2, charId7, null, null, null)
				}
			}));
			return num27;
		}
		Mat? MatAt(int i)
		{
			double t2 = (double)i / (double)n2;
			if (shimmer && !ShimmerPos(t2).HasValue)
			{
				return null;
			}
			return shimmer ? ShimmerMat(g, t2) : RunnerMat(g, t2);
		}
		int SolidShape((double R, double G, double B) tuple)
		{
			List<FillDef> fills2 = ((IEnumerable<Band>)g.Bands).Select((Func<Band, FillDef>)((Band x) => new SolidFill(B8(tuple.R), B8(tuple.G), B8(tuple.B), B8(x.Alpha)))).ToList();
			int num24 = nextId++;
			defs.Write(Shape3(num24, g.Contours, fills2, fillOfBand));
			return num24;
		}
	}

	public static byte[]? Apply(byte[] gfxBytes, MinimapTweaks t, out string? error, out int placed)
	{
		error = null;
		placed = 0;
		MinimapBorder minimapBorder = SmallOf(t);
		MinimapBorder minimapBorder2 = BigOf(t);
		if ((object)minimapBorder == null && (object)minimapBorder2 == null)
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
			Dictionary<int, MgSwf.Tag> dictionary = MgSwf.IndexSprites(d, list);
			int num = 0;
			foreach (MgSwf.Tag item in list)
			{
				bool flag = item.Code == 39 || MgSwf.IsDefineWithId(item.Code);
				if (!flag)
				{
					int code = item.Code;
					bool flag2 = ((code == 1001 || code == 1005 || (uint)(code - 1008) <= 1u) ? true : false);
					flag = flag2;
				}
				if (flag && item.BodyEnd - item.BodyStart >= 2)
				{
					int num2 = MgSwf.U16(d, item.BodyStart);
					if (num2 < 65535 && num2 > num)
					{
						num = num2;
					}
				}
			}
			int nextIdRef = num + 1;
			MemoryStream memoryStream = new MemoryStream();
			Dictionary<int, byte[]> rewritten = new Dictionary<int, byte[]>();
			List<string> list2 = new List<string>();
			(MinimapBorder, string, (double, double, double, double), double)[] array = new (MinimapBorder, string, (double, double, double, double), double)[2]
			{
				(minimapBorder, "HEALTH_ARMOUR_ABILITY_SMALL", SmallAnchor, 1.0),
				(minimapBorder2, "HEALTH_ARMOUR_ABILITY_BIG", BigAnchor, 0.4115226337448559)
			};
			for (int code = 0; code < array.Length; code++)
			{
				var (minimapBorder3, text, anchor, k) = array[code];
				if ((object)minimapBorder3 == null)
				{
					continue;
				}
				int num3 = MgSwf.ExportId(d, list, text) ?? (-1);
				if (num3 < 0 || !dictionary.TryGetValue(num3, out var value))
				{
					list2.Add("нет " + text);
					continue;
				}
				List<BarBox> bars = ((text == "HEALTH_ARMOUR_ABILITY_SMALL") ? SmallBarBoxes(t) : new List<BarBox> { BigBarBox(t, BarPlacement(d, value)) });
				int num4 = BuildBorder(memoryStream, minimapBorder3, anchor, k, bars, t, ref nextIdRef, out var bytesBaked, out var masked);
				if (num4 < 0)
				{
					list2.Add(text + ": все стороны выключены");
					continue;
				}
				rewritten[num3] = RebuildContainer(d, value, num4, minimapBorder3.Layer == "over");
				placed++;
				Console.WriteLine($"[MinimapTweaks] Рамка {text}: {minimapBorder3.Style}/{minimapBorder3.Fill}/{minimapBorder3.Anim}, толщина {minimapBorder3.Width:0.##}, запечено {bytesBaked / 1024} КБ{(masked ? " (под маской)" : "")}.");
			}
			if (nextIdRef >= 65535)
			{
				error = "нет свободных id";
				return gfxBytes;
			}
			if (rewritten.Count == 0)
			{
				error = string.Join("; ", list2);
				return gfxBytes;
			}
			int num5 = list.Where((MgSwf.Tag tg) => tg.Code == 39 && tg.BodyEnd - tg.BodyStart >= 2 && rewritten.ContainsKey(MgSwf.U16(d, tg.BodyStart))).Min((MgSwf.Tag tg) => tg.Start);
			using MemoryStream memoryStream2 = new MemoryStream(d.Length + (int)memoryStream.Length + 256);
			memoryStream2.Write(d, 0, tagStart);
			foreach (MgSwf.Tag item2 in list)
			{
				if (item2.Start == num5)
				{
					memoryStream.Position = 0L;
					memoryStream.CopyTo(memoryStream2);
				}
				if (item2.Code == 39 && item2.BodyEnd - item2.BodyStart >= 2 && rewritten.TryGetValue(MgSwf.U16(d, item2.BodyStart), out byte[] value2))
				{
					memoryStream2.Write(value2);
				}
				else
				{
					memoryStream2.Write(d, item2.Start, item2.End - item2.Start);
				}
			}
			int num6;
			if (list.Count <= 0)
			{
				num6 = d.Length;
			}
			else
			{
				num6 = list[list.Count - 1].End;
			}
			int num7 = num6;
			if (num7 < d.Length)
			{
				memoryStream2.Write(d, num7, d.Length - num7);
			}
			byte[] array2 = memoryStream2.ToArray();
			BitConverter.GetBytes((uint)array2.Length).CopyTo(array2, 4);
			if (list2.Count > 0)
			{
				Console.WriteLine("[MinimapTweaks] Рамка: " + string.Join("; ", list2));
			}
			return array2;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return null;
		}
	}

	private static byte[] RebuildContainer(byte[] d, MgSwf.Tag container, int wrapId, bool over)
	{
		List<MgSwf.Tag> list = MgSwf.Walk(d, container.BodyStart + 4, container.BodyEnd);
		HashSet<int> hashSet = new HashSet<int>();
		int num = -1;
		foreach (MgSwf.Tag item in list)
		{
			if (item.Code == 26)
			{
				MgSwf.Po2Info? po2Info = MgSwf.ParsePlaceObject2(d, item);
				if (po2Info.HasValue)
				{
					MgSwf.Po2Info valueOrDefault = po2Info.GetValueOrDefault();
					if (valueOrDefault.Name == "mgBorderMC")
					{
						continue;
					}
					if (valueOrDefault.Name == "healthArmourMC" && num < 0)
					{
						num = valueOrDefault.Depth;
					}
				}
			}
			int? num2 = MgSwf.DisplayDepth(d, item);
			if (num2.HasValue)
			{
				int valueOrDefault2 = num2.GetValueOrDefault();
				hashSet.Add(valueOrDefault2);
			}
		}
		int num3 = -1;
		if (!over && num > 1)
		{
			for (int num4 = num - 1; num4 >= 1; num4--)
			{
				if (!hashSet.Contains(num4))
				{
					num3 = num4;
					break;
				}
			}
		}
		if (num3 < 0)
		{
			num3 = Math.Min(65535, ((hashSet.Count > 0) ? hashSet.Max() : 0) + 1);
		}
		using MemoryStream memoryStream = new MemoryStream();
		memoryStream.Write(d, container.BodyStart, 4);
		bool flag = false;
		foreach (MgSwf.Tag item2 in list)
		{
			if (item2.Code != 26 || !(MgSwf.ParsePlaceObject2(d, item2)?.Name == "mgBorderMC"))
			{
				if (!flag && (item2.Code == 1 || item2.Code == 0))
				{
					memoryStream.Write(Po2(num3, wrapId, null, null, "mgBorderMC"));
					flag = true;
				}
				memoryStream.Write(d, item2.Start, item2.End - item2.Start);
			}
		}
		if (!flag)
		{
			memoryStream.Write(Po2(num3, wrapId, null, null, "mgBorderMC"));
			memoryStream.Write(new byte[4] { 64, 0, 0, 0 });
		}
		return Tag(39, memoryStream.ToArray());
	}
}
