using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MiamiGraphics.Installer.Controls;

public partial class AnimatedLogo : UserControl, IComponentConnector
{
	private sealed class Piece
	{
		public required FrameworkElement Element;

		public readonly ScaleTransform Scale = new ScaleTransform();

		public readonly SkewTransform Skew = new SkewTransform();

		public readonly TranslateTransform Move = new TranslateTransform();

		public double Delay;

		public double Period;

		public double Phase;
	}

	private const double Tau = Math.PI * 2.0;

	private const double LiquidBottom = 502.0;

	private const double LiquidTop = 4.0;

	private const double FrontLength = 256.0;

	private const double FrontAmp = 9.0;

	private const double FrontSpeed = 62.0;

	private const double BackLength = 205.0;

	private const double BackAmp = 7.0;

	private const double BackSpeed = 41.0;

	private const double IntroDelay = 0.25;

	private const double IntroPiece = 1.2;

	private const double IntroTotal = 1.55;

	private readonly Piece[] _pieces;

	private readonly TranslateTransform _meniscusMove = new TranslateTransform();

	private readonly PathFigureCollection _frontWave;

	private readonly PathFigureCollection _backWave;

	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private readonly bool _motion = SystemParameters.ClientAreaAnimation;

	private bool _hooked;

	private double _last;

	private double _introStart = double.NaN;

	private bool _introSkipped;

	private bool _fill;

	private double _level;

	private double _levelTarget;

	private double _glass;

	private double _liquidVisible;

	private double _glow = 1.0;

	private double _wobble;

	private bool _completeWhenFull;

	private bool _celebrate;

	public double Level
	{
		get
		{
			return _levelTarget;
		}
		set
		{
			_levelTarget = Math.Clamp(value, 0.0, 1.0);
		}
	}

	public AnimatedLogo()
	{
		//IL_006c: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_00ec: Unknown result type (might be due to invalid IL or missing references)
		InitializeComponent();
		_pieces = new Piece[3]
		{
			MakePiece(PieceDrop, new Point(0.145, 0.91), 0.0, 2.7, 0.0),
			MakePiece(PieceArc, new Point(0.373, 0.707), 0.16, 3.4, 1.9),
			MakePiece(PieceStroke, new Point(0.79, 0.955), 0.32, 3.9, 3.7)
		};
		_frontWave = WaveGeometry(256.0, 9.0, closed: true).Figures;
		((Freezable)_frontWave).Freeze();
		_backWave = WaveGeometry(205.0, 7.0, closed: true).Figures;
		((Freezable)_backWave).Freeze();
		Meniscus.Data = WaveGeometry(256.0, 9.0, closed: false);
		Meniscus.RenderTransform = _meniscusMove;
		if (!_motion)
		{
			_introSkipped = true;
		}
		Loaded += (object _, RoutedEventArgs _) =>
		{
			Hook(on: true);
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			Hook(on: false);
		};
	}

	public void BeginFill(double level)
	{
		_introSkipped = true;
		_fill = true;
		_completeWhenFull = false;
		_level = (_levelTarget = Math.Clamp(level, 0.0, 1.0));
		_glass = 1.0;
		Solid.BeginAnimation(UIElement.OpacityProperty, null);
		Solid.Opacity = 1.0;
	}

	public void Complete(bool celebrate)
	{
		if (!_fill)
		{
			if (celebrate)
			{
				Celebrate();
			}
		}
		else
		{
			_levelTarget = 1.0;
			_completeWhenFull = true;
			_celebrate = celebrate;
		}
	}

	public void Reset()
	{
		if (_fill)
		{
			_fill = false;
			_completeWhenFull = false;
			_level = (_levelTarget = 1.0);
			Solid.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(450.0))
			{
				EasingFunction = new QuadraticEase()
			});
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
		double dt = Math.Clamp(totalSeconds - _last, 0.0, 0.1);
		_last = totalSeconds;
		if (double.IsNaN(_introStart))
		{
			_introStart = totalSeconds + 0.25;
		}
		double num = totalSeconds - _introStart;
		bool flag = _introSkipped || num > 1.55;
		_wobble = Approach(_wobble, ((_motion & flag) && !_fill) ? 1 : 0, dt, _fill ? 6.0 : 1.2);
		Piece[] pieces = _pieces;
		foreach (Piece piece in pieces)
		{
			double s = 1.0;
			double ty = 0.0;
			double op = 1.0;
			if (!_introSkipped)
			{
				double num2 = (num - piece.Delay) / 1.2;
				if (num2 <= 0.0)
				{
					op = 0.0;
				}
				else if (num2 < 1.0)
				{
					IntroPose(num2, out s, out ty, out op);
				}
			}
			double num3 = 0.016 * _wobble * Math.Sin(Math.PI * 2.0 * totalSeconds / piece.Period + piece.Phase);
			piece.Scale.ScaleX = s * (1.0 + num3);
			piece.Scale.ScaleY = s * (1.0 - num3);
			piece.Skew.AngleX = 1.1 * _wobble * Math.Sin(Math.PI * 2.0 * totalSeconds / (piece.Period * 1.37) + piece.Phase * 1.7);
			piece.Move.Y = ty;
			piece.Element.Opacity = op;
		}
		Float.Y = (_motion ? (9.0 * Math.Sin(Math.PI * 2.0 * totalSeconds / 5.2) * (1.0 - 0.6 * _liquidVisible)) : 0.0);
		double num4 = (_introSkipped ? 1.0 : SmoothStep(0.0, 1.0, num / 1.6));
		_glow = Approach(_glow, _fill ? (0.3 + 0.7 * _level) : 1.0, dt, 3.0);
		Glow.Opacity = num4 * _glow * (_motion ? (0.82 + 0.18 * Math.Sin(Math.PI * 2.0 * totalSeconds / 4.6)) : 0.9);
		UpdateLiquid(totalSeconds, dt);
	}

	private void UpdateLiquid(double t, double dt)
	{
		_liquidVisible = Approach(_liquidVisible, _fill ? 1 : 0, dt, 4.0);
		if (!_fill && _liquidVisible < 0.003)
		{
			if (Solid.Clip != null || BackLiquid.Clip != null)
			{
				Solid.Clip = null;
				BackLiquid.Clip = null;
				Image glass = Glass;
				Image backLiquid = BackLiquid;
				double num = (MeniscusLayer.Opacity = 0.0);
				double opacity = (backLiquid.Opacity = num);
				glass.Opacity = opacity;
				_glass = 0.0;
			}
			return;
		}
		_level = Approach(_level, _levelTarget, dt, _completeWhenFull ? 3.4 : 2.4);
		double num4 = 502.0 - _level * 498.0;
		double x = (_motion ? (0.0 - t * 62.0 % 256.0) : 0.0);
		double x2 = (_motion ? (-205.0 + t * 41.0 % 205.0) : (-102.5));
		_meniscusMove.X = x;
		_meniscusMove.Y = num4;
		Solid.Clip = Shifted(_frontWave, x, num4);
		BackLiquid.Clip = Shifted(_backWave, x2, num4 - 8.0);
		_glass = Approach(_glass, _fill ? 0.14 : 0.0, dt, 2.2);
		Glass.Opacity = _glass;
		BackLiquid.Opacity = 0.42 * _liquidVisible;
		MeniscusLayer.Opacity = 0.55 * _liquidVisible * SmoothStep(0.0, 0.05, _level) * SmoothStep(1.0, 0.94, _level);
		if (_completeWhenFull && _level > 0.996)
		{
			_completeWhenFull = false;
			_fill = false;
			_level = (_levelTarget = 1.0);
			if (_celebrate)
			{
				Celebrate();
			}
		}
	}

	private void Celebrate()
	{
		if (_motion)
		{
			TimeSpan timeSpan = TimeSpan.FromMilliseconds(1800.0);
			CubicEase easingFunction = new CubicEase
			{
				EasingMode = EasingMode.EaseOut
			};
			RippleScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.95, 1.6, timeSpan)
			{
				EasingFunction = easingFunction
			});
			RippleScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.95, 1.6, timeSpan)
			{
				EasingFunction = easingFunction
			});
			Ripple.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.32, 0.0, timeSpan)
			{
				EasingFunction = easingFunction
			});
		}
	}

	private static void IntroPose(double u, out double s, out double ty, out double op)
	{
		double num = 1.0 - Math.Pow(1.0 - u, 3.0);
		double num2 = Math.Min(1.0, u / 0.6);
		op = num2 * (2.0 - num2);
		ty = -16.0 * (1.0 - num);
		s = 0.965 + 0.035 * num;
	}

	private static Piece MakePiece(FrameworkElement el, Point origin, double delay, double period, double phase)
	{
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		Piece piece = new Piece
		{
			Element = el,
			Delay = delay,
			Period = period,
			Phase = phase
		};
		el.RenderTransformOrigin = origin;
		el.RenderTransform = new TransformGroup
		{
			Children = 
			{
				(Transform)piece.Scale,
				(Transform)piece.Skew,
				(Transform)piece.Move
			}
		};
		el.Opacity = 0.0;
		return piece;
	}

	private static PathGeometry WaveGeometry(double length, double amp, bool closed)
	{
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_0055: Unknown result type (might be due to invalid IL or missing references)
		//IL_0091: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a7: Unknown result type (might be due to invalid IL or missing references)
		PathFigure pathFigure = new PathFigure
		{
			StartPoint = new Point(0.0 - length, 0.0),
			IsClosed = closed,
			IsFilled = closed
		};
		PointCollection pointCollection = new PointCollection();
		for (double num = 0.0 - length + 4.0; num <= 512.0 + length; num += 4.0)
		{
			pointCollection.Add(new Point(num, amp * Math.Sin(Math.PI * 2.0 * num / length)));
		}
		if (closed)
		{
			pointCollection.Add(new Point(512.0 + length, 560.0));
			pointCollection.Add(new Point(0.0 - length, 560.0));
		}
		pathFigure.Segments.Add(new PolyLineSegment(pointCollection, isStroked: true));
		return new PathGeometry(new PathFigure[1] { pathFigure });
	}

	private static Geometry Shifted(PathFigureCollection wave, double x, double y)
	{
		PathGeometry pathGeometry = new PathGeometry(wave)
		{
			Transform = new TranslateTransform(x, y)
		};
		((Freezable)pathGeometry).Freeze();
		return pathGeometry;
	}

	private static double Approach(double current, double target, double dt, double rate)
	{
		return target + (current - target) * Math.Exp((0.0 - rate) * dt);
	}

	private static double SmoothStep(double edge0, double edge1, double x)
	{
		double num = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
		return num * num * (3.0 - 2.0 * num);
	}
}
