using System;
using System.Threading;
using System.Threading.Tasks;

namespace MiamiGraphics.Core.System.Disk;

public sealed class DiskPacer : IDisposable
{
	internal const int MinSleepMs = 20;

	internal const int MaxSleepMs = 1000;

	internal const double MaxDebtMs = 3000.0;

	private readonly DiskGovernor _g;

	private readonly char[] _letters;

	private readonly long _started;

	private long _mark;

	private double _debt;

	private bool _disposed;

	public string? Label { get; }

	public long Bytes { get; private set; }

	public long WaitedMs { get; private set; }

	public double MinScale { get; private set; } = 1.0;

	internal long ElapsedMs => _g.Now() - _started;

	internal DiskPacer(DiskGovernor g, char[] letters, string? label)
	{
		_g = g;
		_letters = letters;
		Label = label;
		_started = (_mark = g.Now());
	}

	public void Pace(long bytes, CancellationToken ct = default(CancellationToken))
	{
		int num = Account(bytes);
		if (num > 0)
		{
			_g.Sleep(num, ct);
		}
		_mark = _g.Now();
	}

	public async ValueTask PaceAsync(long bytes, CancellationToken ct = default(CancellationToken))
	{
		int num = Account(bytes);
		if (num > 0)
		{
			await _g.SleepAsync(num, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		_mark = _g.Now();
	}

	private int Account(long bytes)
	{
		if (bytes > 0)
		{
			Bytes += bytes;
			_g.Report(_letters, bytes);
		}
		long num = _g.Now();
		long num2 = Math.Max(0L, num - _mark);
		double num3 = _g.ScaleFor(_letters);
		if (num3 < MinScale)
		{
			MinScale = num3;
		}
		if (num3 >= 0.999)
		{
			_debt = 0.0;
			return 0;
		}
		_debt = Math.Min(3000.0, _debt + (double)num2 * (1.0 / num3 - 1.0));
		if (_debt < 20.0)
		{
			return 0;
		}
		int num4 = (int)Math.Min(_debt, 1000.0);
		_debt -= num4;
		WaitedMs += num4;
		return num4;
	}

	public void Dispose()
	{
		if (!_disposed)
		{
			_disposed = true;
			_g.EndLease(this);
		}
	}
}
