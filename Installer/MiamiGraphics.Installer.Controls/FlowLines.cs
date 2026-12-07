using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace MiamiGraphics.Installer.Controls;

public sealed class FlowLines : FrameworkElement
{
	private sealed class Line
	{
		public required Point[] Points;

		public required double[] Along;

		public double Width;

		public double Alpha;

		public double Dash;

		public double Duration;

		public double Phase;

		public double Length;
	}

	private const double ViewW = 696.0;

	private const double ViewH = 316.0;

	private const double Gap = 0.45;

	private const double Tau = Math.PI * 2.0;

	private readonly List<Line> _lines = Build();

	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private bool _hooked;

	public static readonly DependencyProperty ColorProperty = DependencyProperty.Register("Color", typeof(Color), typeof(FlowLines), (PropertyMetadata)(object)new FrameworkPropertyMetadata((object)Color.FromRgb(250, 250, 250), FrameworkPropertyMetadataOptions.AffectsRender));

	private const double MinFrame = 0.03133333333333333;

	private double _lastFrame;

	private const int Steps = 48;

	public Color Color
	{
		get
		{
			return (Color)((DependencyObject)this).GetValue(ColorProperty);
		}
		set
		{
			((DependencyObject)this).SetValue(ColorProperty, (object)value);
		}
	}

	public FlowLines()
	{
		IsHitTestVisible = false;
		if (SystemParameters.ClientAreaAnimation)
		{
			Loaded += (object _, RoutedEventArgs _) =>
			{
				Hook(on: true);
			};
			Unloaded += (object _, RoutedEventArgs _) =>
			{
				Hook(on: false);
			};
		}
	}

	private void Hook(bool on)
	{
		if (on != _hooked)
		{
			_hooked = on;
			if (on)
			{
				CompositionTarget.Rendering += OnFrame;
			}
			else
			{
				CompositionTarget.Rendering -= OnFrame;
			}
		}
	}

	private void OnFrame(object? sender, EventArgs e)
	{
		double totalSeconds = _clock.Elapsed.TotalSeconds;
		if (!(totalSeconds - _lastFrame < 0.03133333333333333))
		{
			_lastFrame = totalSeconds;
			InvalidateVisual();
		}
	}

	protected override void OnRender(DrawingContext dc)
	{
		//IL_00ad: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c7: Unknown result type (might be due to invalid IL or missing references)
		//IL_021c: Unknown result type (might be due to invalid IL or missing references)
		double actualWidth = ActualWidth;
		double actualHeight = ActualHeight;
		if (actualWidth <= 0.0 || actualHeight <= 0.0)
		{
			return;
		}
		double num = Math.Min(actualWidth / 696.0, actualHeight / 316.0);
		double num2 = (actualWidth - 696.0 * num) / 2.0;
		double num3 = (actualHeight - 316.0 * num) / 2.0;
		Rect view = new Rect((0.0 - num2) / num - 4.0, (0.0 - num3) / num - 4.0, actualWidth / num + 8.0, actualHeight / num + 8.0);
		dc.PushClip(new RectangleGeometry(new Rect(0.0, 0.0, actualWidth, actualHeight)));
		dc.PushTransform(new MatrixTransform(num, 0.0, 0.0, num, num2, num3));
		double totalSeconds = _clock.Elapsed.TotalSeconds;
		Color color = Color;
		foreach (Line line in _lines)
		{
			double num4 = line.Dash * line.Length;
			double num5 = 0.45 * line.Length;
			double num6 = num4 + num5;
			double num7 = (totalSeconds / line.Duration + line.Phase) % 1.0;
			double value = line.Alpha * (0.45 + 0.15 * Math.Sin(Math.PI * 2.0 * (totalSeconds / (line.Duration * 0.6) + line.Phase)));
			StreamGeometry streamGeometry = new StreamGeometry();
			using (StreamGeometryContext ctx = streamGeometry.Open())
			{
				for (double num8 = num7 * num6 - num6; num8 < line.Length; num8 += num6)
				{
					double num9 = Math.Max(0.0, num8);
					double num10 = Math.Min(line.Length, num8 + num4);
					if (num10 - num9 > 0.5)
					{
						AddPiece(ctx, line, num9, num10, view);
					}
				}
			}
			((Freezable)streamGeometry).Freeze();
			if (!streamGeometry.IsEmpty())
			{
				SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(Math.Clamp(value, 0.0, 1.0) * (double)(int)color.A), color.R, color.G, color.B));
				((Freezable)solidColorBrush).Freeze();
				Pen pen = new Pen(solidColorBrush, line.Width)
				{
					StartLineCap = PenLineCap.Round,
					EndLineCap = PenLineCap.Round,
					LineJoin = PenLineJoin.Round
				};
				((Freezable)pen).Freeze();
				dc.DrawGeometry(null, pen, streamGeometry);
			}
		}
		dc.Pop();
		dc.Pop();
	}

	private static void AddPiece(StreamGeometryContext ctx, Line l, double a, double b, Rect view)
	{
		//IL_000a: Unknown result type (might be due to invalid IL or missing references)
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0060: Unknown result type (might be due to invalid IL or missing references)
		//IL_0065: Unknown result type (might be due to invalid IL or missing references)
		//IL_0081: Unknown result type (might be due to invalid IL or missing references)
		//IL_0082: Unknown result type (might be due to invalid IL or missing references)
		//IL_0094: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ae: Unknown result type (might be due to invalid IL or missing references)
		int num = Array.BinarySearch(l.Along, a);
		if (num < 0)
		{
			num = ~num;
		}
		num = Math.Clamp(num, 1, l.Points.Length - 1);
		int num2 = Array.BinarySearch(l.Along, b);
		if (num2 < 0)
		{
			num2 = ~num2;
		}
		num2 = Math.Clamp(num2, 1, l.Points.Length - 1);
		Point val = At(l, num, a);
		List<Point> pts = new List<Point>(num2 - num + 2);
		bool started = false;
		Point prev = val;
		for (int i = num; i < num2; i++)
		{
			Visit(l.Points[i]);
		}
		Visit(At(l, num2, b));
		Flush();
		void Flush()
		{
			if (pts.Count > 0)
			{
				ctx.PolyLineTo(pts, isStroked: true, isSmoothJoin: true);
			}
			pts.Clear();
		}
		void Visit(Point p)
		{
			//IL_0006: Unknown result type (might be due to invalid IL or missing references)
			//IL_0015: Unknown result type (might be due to invalid IL or missing references)
			//IL_006a: Unknown result type (might be due to invalid IL or missing references)
			//IL_006b: Unknown result type (might be due to invalid IL or missing references)
			//IL_004c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0033: Unknown result type (might be due to invalid IL or missing references)
			if (view.Contains(p) || view.Contains(prev))
			{
				if (!started)
				{
					ctx.BeginFigure(prev, isFilled: false, isClosed: false);
					started = true;
				}
				pts.Add(p);
			}
			else if (started)
			{
				Flush();
				started = false;
			}
			prev = p;
		}
	}

	private static Point At(Line l, int k, double d)
	{
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0050: Unknown result type (might be due to invalid IL or missing references)
		//IL_0058: Unknown result type (might be due to invalid IL or missing references)
		//IL_005d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0091: Unknown result type (might be due to invalid IL or missing references)
		double num = l.Along[k - 1];
		double num2 = l.Along[k];
		double num3 = ((num2 > num) ? Math.Clamp((d - num) / (num2 - num), 0.0, 1.0) : 0.0);
		Point val = l.Points[k - 1];
		Point val2 = l.Points[k];
		return new Point(val.X + (val2.X - val.X) * num3, val.Y + (val2.Y - val.Y) * num3);
	}

	private static List<Line> Build()
	{
		//IL_005b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0060: Unknown result type (might be due to invalid IL or missing references)
		//IL_0062: Unknown result type (might be due to invalid IL or missing references)
		//IL_0089: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00db: Unknown result type (might be due to invalid IL or missing references)
		//IL_0104: Unknown result type (might be due to invalid IL or missing references)
		//IL_0109: Unknown result type (might be due to invalid IL or missing references)
		//IL_010b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0115: Unknown result type (might be due to invalid IL or missing references)
		//IL_0120: Unknown result type (might be due to invalid IL or missing references)
		//IL_0122: Unknown result type (might be due to invalid IL or missing references)
		//IL_0124: Unknown result type (might be due to invalid IL or missing references)
		//IL_0126: Unknown result type (might be due to invalid IL or missing references)
		//IL_012f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0131: Unknown result type (might be due to invalid IL or missing references)
		//IL_0133: Unknown result type (might be due to invalid IL or missing references)
		//IL_0135: Unknown result type (might be due to invalid IL or missing references)
		//IL_015e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0169: Unknown result type (might be due to invalid IL or missing references)
		//IL_016e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0173: Unknown result type (might be due to invalid IL or missing references)
		List<Line> list = new List<Line>(72);
		int[] array = new int[2] { 1, -1 };
		foreach (int position in array)
		{
			int j;
			for (j = 0; j < 36; j++)
			{
				Point val = new Point(0.0 - X(380.0), (double)(-(189 + j * 6)));
				Point b = val;
				Point c = new Point(0.0 - X(312.0), (double)(216 - j * 6));
				Point val2 = new Point(X(152.0), (double)(343 - j * 6));
				Point b2 = new Point(X(616.0), (double)(470 - j * 6));
				Point val3 = new Point(X(684.0), (double)(875 - j * 6));
				Point d = val3;
				List<Point> list2 = new List<Point>(97) { val };
				Flatten(list2, val, b, c, val2);
				Flatten(list2, val2, b2, val3, d);
				double[] array2 = new double[list2.Count];
				for (int k = 1; k < list2.Count; k++)
				{
					int num = k;
					double num2 = array2[k - 1];
					Vector val4 = list2[k] - list2[k - 1];
					array2[num] = num2 + val4.Length;
				}
				list.Add(new Line
				{
					Points = list2.ToArray(),
					Along = array2,
					Width = 0.5 + (double)j * 0.03,
					Alpha = Math.Min(1.0, 0.1 + (double)j * 0.03),
					Dash = 0.5 + (double)((j * 11 + ((position <= 0) ? 3 : 0)) % 7) * 0.05,
					Duration = 26 + (j * 7 + ((position > 0) ? 3 : 8)) % 13,
					Phase = (double)((j * 13 + ((position <= 0) ? 5 : 0)) % 23) / 23.0,
					Length = array2[^1]
				});
			}
			double X(double v)
			{
				return v - (double)(j * 5 * position);
			}
		}
		return list;
	}

	private static void Flatten(List<Point> into, Point a, Point b, Point c, Point d)
	{
		//IL_00b7: Unknown result type (might be due to invalid IL or missing references)
		for (int i = 1; i <= 48; i++)
		{
			double num = (double)i / 48.0;
			double num2 = 1.0 - num;
			into.Add(new Point(num2 * num2 * num2 * a.X + 3.0 * num2 * num2 * num * b.X + 3.0 * num2 * num * num * c.X + num * num * num * d.X, num2 * num2 * num2 * a.Y + 3.0 * num2 * num2 * num * b.Y + 3.0 * num2 * num * num * c.Y + num * num * num * d.Y));
		}
	}
}
