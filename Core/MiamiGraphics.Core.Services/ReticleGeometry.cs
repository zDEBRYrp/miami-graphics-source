using System;
using System.Collections.Generic;
using System.Linq;

namespace MiamiGraphics.Core.Services;

public static class ReticleGeometry
{
	public sealed record Contour(List<(double X, double Y)> Pts, bool Hole);

	internal static double Deg360(double v)
	{
		v = ReticleAnimSpec.Fin(v) % 360.0;
		if (!(v < 0.0))
		{
			return v;
		}
		return v + 360.0;
	}

	private static double Area2(List<(double X, double Y)> p)
	{
		double num = 0.0;
		for (int i = 0; i < p.Count; i++)
		{
			(double X, double Y) tuple = p[i];
			double item = tuple.X;
			double item2 = tuple.Y;
			(double X, double Y) tuple2 = p[(i + 1) % p.Count];
			double item3 = tuple2.X;
			double item4 = tuple2.Y;
			num += item * item4 - item3 * item2;
		}
		return num;
	}

	private static Contour Oriented(Contour c)
	{
		double num = Area2(c.Pts);
		if ((num < 0.0 && !c.Hole) || (num > 0.0 && c.Hole))
		{
			List<(double, double)> list = new List<(double, double)>(c.Pts);
			list.Reverse();
			return c with
			{
				Pts = list
			};
		}
		return c;
	}

	private static (double X, double Y) Rot((double X, double Y) p, double deg)
	{
		if (deg == 0.0)
		{
			return p;
		}
		double num = deg * Math.PI / 180.0;
		double num2 = Math.Cos(num);
		double num3 = Math.Sin(num);
		return (X: p.X * num2 - p.Y * num3, Y: p.X * num3 + p.Y * num2);
	}

	private static List<(double X, double Y)> Rotated(IEnumerable<(double X, double Y)> pts, double deg)
	{
		return pts.Select(((double X, double Y) p) => Rot(p, deg)).ToList();
	}

	public static Contour Offset(Contour c, double d)
	{
		c = Oriented(c);
		List<(double, double)> pts = c.Pts;
		int count = pts.Count;
		List<(double, double)> list = new List<(double, double)>(count);
		for (int i = 0; i < count; i++)
		{
			(double, double) a = pts[(i + count - 1) % count];
			(double, double) tuple = pts[i];
			(double, double) b = pts[(i + 1) % count];
			(double, double) tuple2 = Normal(a, tuple);
			(double, double) tuple3 = Normal(tuple, b);
			double num = tuple2.Item1 * tuple3.Item1 + tuple2.Item2 * tuple3.Item2;
			double num2 = Math.Min(1.0 / Math.Max(1.0 + num, 0.25), 4.0);
			list.Add((tuple.Item1 + (tuple2.Item1 + tuple3.Item1) * d * num2, tuple.Item2 + (tuple2.Item2 + tuple3.Item2) * d * num2));
		}
		return new Contour(list, c.Hole);
		static (double X, double Y) Normal((double X, double Y) tuple5, (double X, double Y) tuple4)
		{
			double num3 = tuple4.X - tuple5.X;
			double num4 = tuple4.Y - tuple5.Y;
			double num5 = Math.Sqrt(num3 * num3 + num4 * num4);
			if (num5 != 0.0)
			{
				return (X: num4 / num5, Y: (0.0 - num3) / num5);
			}
			return (X: 0.0, Y: 0.0);
		}
	}

	public static (int X, int Y) Tw((double X, double Y) p)
	{
		return (X: (int)Math.Round(p.X * 20.0), Y: (int)Math.Round(p.Y * 20.0));
	}

	public static List<(List<(int X, int Y)> Pts, bool Hole)> ToTwips(IEnumerable<Contour> cs)
	{
		List<(List<(int, int)>, bool)> list = new List<(List<(int, int)>, bool)>();
		foreach (Contour c in cs)
		{
			Contour contour = Oriented(c);
			List<(int, int)> list2 = new List<(int, int)>(contour.Pts.Count);
			foreach (var pt in contour.Pts)
			{
				(int, int) tuple = Tw(pt);
				if (list2.Count != 0)
				{
					(int, int) tuple2 = list2[list2.Count - 1];
					(int, int) tuple3 = tuple;
					if (tuple2.Item1 == tuple3.Item1 && tuple2.Item2 == tuple3.Item2)
					{
						continue;
					}
				}
				list2.Add(tuple);
			}
			while (list2.Count > 1)
			{
				(int, int) tuple3 = list2[0];
				(int, int) tuple2 = list2[list2.Count - 1];
				if (tuple3.Item1 != tuple2.Item1 || tuple3.Item2 != tuple2.Item2)
				{
					break;
				}
				list2.RemoveAt(list2.Count - 1);
			}
			if (list2.Count >= 3)
			{
				list.Add((list2, contour.Hole));
			}
		}
		return list;
	}

	public static List<Contour>? Dot(ReticleBuildSpec spec)
	{
		ReticleShapeSpec shapeOrDefault = spec.ShapeOrDefault;
		double num = spec.DotSize / 2.0;
		string dotKind = shapeOrDefault.DotKind;
		List<(double, double)> pts;
		if (!(dotKind == "square"))
		{
			if (!(dotKind == "diamond"))
			{
				return null;
			}
			double num2 = num * Math.Sqrt(2.0);
			pts = new List<(double, double)>
			{
				(0.0, 0.0 - num2),
				(num2, 0.0),
				(0.0, num2),
				(0.0 - num2, 0.0)
			};
		}
		else
		{
			pts = new List<(double, double)>
			{
				(0.0 - num, 0.0 - num),
				(num, 0.0 - num),
				(num, num),
				(0.0 - num, num)
			};
		}
		return new List<Contour>
		{
			new Contour(Rotated(pts, shapeOrDefault.Rotation), Hole: false)
		};
	}

	public static List<Contour>? Ring(ReticleBuildSpec spec)
	{
		ReticleShapeSpec shapeOrDefault = spec.ShapeOrDefault;
		if (shapeOrDefault.RingSegments < 2)
		{
			return null;
		}
		int ringSegments = shapeOrDefault.RingSegments;
		double r = spec.RingRadius + spec.RingThickness / 2.0;
		double num = Math.Max(spec.RingRadius - spec.RingThickness / 2.0, 0.0);
		double num2 = 360.0 / (double)ringSegments;
		double num3 = Math.Min(shapeOrDefault.RingGap, num2 * 0.8);
		double num4 = shapeOrDefault.RingRotation + shapeOrDefault.Rotation;
		List<Contour> list = new List<Contour>();
		for (int i = 0; i < ringSegments; i++)
		{
			double a0 = (double)i * num2 + num3 / 2.0 + num4;
			double a1 = (double)(i + 1) * num2 - num3 / 2.0 + num4;
			int m = Math.Max((int)Math.Ceiling((a1 - a0) / 6.0), 2);
			List<(double, double)> list2 = new List<(double, double)>();
			for (int j = 0; j <= m; j++)
			{
				list2.Add(At(r, j));
			}
			if (num > 0.0)
			{
				for (int num5 = m; num5 >= 0; num5--)
				{
					list2.Add(At(num, num5));
				}
			}
			else
			{
				list2.Add((0.0, 0.0));
			}
			list.Add(new Contour(list2, Hole: false));
			(double X, double Y) At(double num8, int num7)
			{
				double num6 = (a0 + (a1 - a0) * (double)num7 / (double)m) * Math.PI / 180.0;
				return (X: num8 * Math.Sin(num6), Y: (0.0 - num8) * Math.Cos(num6));
			}
		}
		return list;
	}

	public static List<Contour> Extras(ReticleBuildSpec spec)
	{
		ReticleShapeSpec shapeOrDefault = spec.ShapeOrDefault;
		double thickness = spec.Thickness;
		List<Contour> list = new List<Contour>();
		if (shapeOrDefault.Corners)
		{
			double cornerSize = shapeOrDefault.CornerSize;
			double num = Math.Max(shapeOrDefault.CornerLength, thickness);
			(double, double)[] array = new (double, double)[4]
			{
				(1.0, 1.0),
				(-1.0, 1.0),
				(-1.0, -1.0),
				(1.0, -1.0)
			};
			for (int i = 0; i < array.Length; i++)
			{
				(double, double) tuple = array[i];
				double fx = tuple.Item1;
				double fy = tuple.Item2;
				IEnumerable<(double, double)> pts = new (double, double)[6]
				{
					(0.0 - cornerSize, 0.0 - cornerSize),
					(0.0 - cornerSize + num, 0.0 - cornerSize),
					(0.0 - cornerSize + num, 0.0 - cornerSize + thickness),
					(0.0 - cornerSize + thickness, 0.0 - cornerSize + thickness),
					(0.0 - cornerSize + thickness, 0.0 - cornerSize + num),
					(0.0 - cornerSize, 0.0 - cornerSize + num)
				}.Select(((double X, double Y) p) => (p.X * fx, p.Y * fy));
				list.Add(new Contour(Rotated(pts, shapeOrDefault.Rotation), Hole: false));
			}
		}
		if (shapeOrDefault.Chevron)
		{
			double chevronSize = shapeOrDefault.ChevronSize;
			double num2 = shapeOrDefault.ChevronAngle * Math.PI / 180.0;
			double num3 = Math.Tan(num2);
			double num4 = thickness / Math.Cos(num2);
			double chevronOffset = shapeOrDefault.ChevronOffset;
			List<(double, double)> pts2 = new List<(double, double)>
			{
				(0.0, chevronOffset),
				(chevronSize, chevronOffset + chevronSize * num3),
				(chevronSize, chevronOffset + chevronSize * num3 + num4),
				(0.0, chevronOffset + num4),
				(0.0 - chevronSize, chevronOffset + chevronSize * num3 + num4),
				(0.0 - chevronSize, chevronOffset + chevronSize * num3)
			};
			list.Add(new Contour(Rotated(pts2, shapeOrDefault.Rotation), Hole: false));
		}
		string frameKind = shapeOrDefault.FrameKind;
		if (!(frameKind == "diamond"))
		{
			if (frameKind == "square")
			{
				double frameSize = shapeOrDefault.FrameSize;
				list.Add(new Contour(Rotated(Poly(frameSize + thickness / 2.0), shapeOrDefault.Rotation), Hole: false));
				if (frameSize - thickness / 2.0 >= 0.5)
				{
					list.Add(new Contour(Rotated(Poly(frameSize - thickness / 2.0), shapeOrDefault.Rotation), Hole: true));
				}
			}
		}
		else
		{
			double frameSize2 = shapeOrDefault.FrameSize;
			double num5 = thickness / 2.0 * Math.Sqrt(2.0);
			list.Add(new Contour(Rotated(Poly2(frameSize2 + num5), shapeOrDefault.Rotation), Hole: false));
			if (frameSize2 - num5 >= 0.5)
			{
				list.Add(new Contour(Rotated(Poly2(frameSize2 - num5), shapeOrDefault.Rotation), Hole: true));
			}
		}
		return list;
		static List<(double X, double Y)> Poly(double r)
		{
			return new List<(double, double)>
			{
				(0.0 - r, 0.0 - r),
				(r, 0.0 - r),
				(r, r),
				(0.0 - r, r)
			};
		}
		static List<(double X, double Y)> Poly2(double r)
		{
			return new List<(double, double)>
			{
				(0.0, 0.0 - r),
				(r, 0.0),
				(0.0, r),
				(0.0 - r, 0.0)
			};
		}
	}

	public static List<Contour> Outlined(IEnumerable<Contour> cs, double ow)
	{
		return cs.Select((Contour c) => Offset(c, ow)).ToList();
	}

	public static (int R, int G, int B, int A) OutlineFill(ReticleBuildSpec spec, (int R, int G, int B) main)
	{
		ReticleShapeSpec shapeOrDefault = spec.ShapeOrDefault;
		if (shapeOrDefault.OutlineColor == null && !shapeOrDefault.OutlineOpacity.HasValue)
		{
			return (R: 0, G: 0, B: 0, A: 127);
		}
		int? outlineOpacity = shapeOrDefault.OutlineOpacity;
		int num;
		if (outlineOpacity.HasValue)
		{
			int valueOrDefault = outlineOpacity.GetValueOrDefault();
			num = (int)Math.Round((double)Math.Clamp(valueOrDefault, 0, 100) * 255.0 / 100.0);
		}
		else
		{
			num = 127;
		}
		int item = num;
		var (o, o2, o3) = ReticleAnimScript.Rgb(shapeOrDefault.OutlineColor, (r: 0, g: 0, b: 0));
		return (R: F(o, main.R), G: F(o2, main.G), B: F(o3, main.B), A: item);
		static int F(int num2, int m)
		{
			if (num2 != 0)
			{
				return Math.Clamp(num2 + 255 - m, 0, 255);
			}
			return 0;
		}
	}
}
