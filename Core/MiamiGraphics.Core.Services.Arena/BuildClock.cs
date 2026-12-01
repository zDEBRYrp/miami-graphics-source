using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace MiamiGraphics.Core.Services.Arena;

public sealed class BuildClock : IDisposable
{
	private static readonly AsyncLocal<BuildClock?> _current = new AsyncLocal<BuildClock>();

	private readonly BuildClock? _outer;

	private readonly Stopwatch _lap = Stopwatch.StartNew();

	private readonly Stopwatch _total = Stopwatch.StartNew();

	private readonly List<(string stage, double sec)> _laps = new List<(string, double)>();

	private readonly Action<string, double>? _onLap;

	private readonly CancellationToken _stop;

	public IReadOnlyList<(string stage, double sec)> Laps
	{
		get
		{
			lock (_laps)
			{
				return _laps.ToList();
			}
		}
	}

	public double Total => _total.Elapsed.TotalSeconds;

	private BuildClock(BuildClock? outer, Action<string, double>? onLap, CancellationToken stop)
	{
		_outer = outer;
		_onLap = onLap;
		_stop = stop;
	}

	public static BuildClock Begin(Action<string, double>? onLap = null, CancellationToken stop = default(CancellationToken))
	{
		BuildClock buildClock = new BuildClock(_current.Value, onLap, stop);
		_current.Value = buildClock;
		return buildClock;
	}

	public static void Lap(string stage)
	{
		BuildClock value = _current.Value;
		if (value == null)
		{
			return;
		}
		for (BuildClock buildClock = value; buildClock != null; buildClock = buildClock._outer)
		{
			buildClock._stop.ThrowIfCancellationRequested();
		}
		double totalSeconds;
		lock (value._laps)
		{
			totalSeconds = value._lap.Elapsed.TotalSeconds;
			value._laps.Add((stage, totalSeconds));
			value._lap.Restart();
		}
		for (BuildClock buildClock2 = value; buildClock2 != null; buildClock2 = buildClock2._outer)
		{
			if (buildClock2._onLap != null)
			{
				try
				{
					buildClock2._onLap(stage, totalSeconds);
					break;
				}
				catch
				{
					break;
				}
			}
		}
	}

	public string Summary(double min = 0.1)
	{
		CultureInfo inv = CultureInfo.InvariantCulture;
		return Total.ToString("F1", inv) + " с: " + string.Join(", ", from l in Laps
			where l.sec >= min
			select l.stage + " " + l.sec.ToString("F1", inv));
	}

	public void Dispose()
	{
		if (_current.Value == this)
		{
			_current.Value = _outer;
		}
	}
}
