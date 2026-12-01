using System;
using System.Diagnostics;
using System.Threading;

namespace MiamiGraphics.Core.CrashReports;

public sealed class HangWatchdog : IDisposable
{
	private readonly Func<Action, bool> _post;

	private readonly TimeSpan _threshold;

	private readonly TimeSpan _poll;

	private readonly Action<TimeSpan> _onHang;

	private readonly Action<TimeSpan>? _onRecovered;

	private readonly Func<bool> _skip;

	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private readonly CancellationTokenSource _cts = new CancellationTokenSource();

	private Thread? _thread;

	private long _pingSentMs = -1L;

	private long _generation;

	private volatile bool _reported;

	public HangWatchdog(Func<Action, bool> postToUi, TimeSpan? threshold = null, TimeSpan? poll = null, Action<TimeSpan>? onHang = null, Action<TimeSpan>? onRecovered = null, Func<bool>? skip = null)
	{
		_post = postToUi;
		_threshold = threshold ?? TimeSpan.FromSeconds(2.0);
		_poll = poll ?? TimeSpan.FromMilliseconds(250.0);
		_onHang = onHang ?? ((Action<TimeSpan>)((TimeSpan _) =>
		{
		}));
		_onRecovered = onRecovered;
		_skip = skip ?? ((Func<bool>)(() => false));
	}

	public void Start()
	{
		if (_thread == null)
		{
			_thread = new Thread(Loop)
			{
				IsBackground = true,
				Name = "mg-hang-watchdog"
			};
			_thread.Start();
		}
	}

	private void Loop()
	{
		long num = _clock.ElapsedMilliseconds;
		while (!_cts.IsCancellationRequested)
		{
			try
			{
				if (_cts.Token.WaitHandle.WaitOne(_poll))
				{
					break;
				}
			}
			catch
			{
				break;
			}
			long now = _clock.ElapsedMilliseconds;
			long num2 = now - num;
			num = now;
			try
			{
				if (_skip())
				{
					Reset();
					continue;
				}
				if ((double)num2 > _threshold.TotalMilliseconds * 1.5)
				{
					Reset();
				}
				long num3 = Volatile.Read(in _pingSentMs);
				if (num3 < 0)
				{
					long gen = Interlocked.Increment(ref _generation);
					Volatile.Write(ref _pingSentMs, now);
					if (!_post(() =>
					{
						Ack(gen, now);
					}))
					{
						Volatile.Write(ref _pingSentMs, -1L);
					}
				}
				else
				{
					long num4 = now - num3;
					if (!_reported && (double)num4 >= _threshold.TotalMilliseconds)
					{
						_reported = true;
						_onHang(TimeSpan.FromMilliseconds(num4));
					}
				}
			}
			catch
			{
			}
		}
	}

	private void Reset()
	{
		Interlocked.Increment(ref _generation);
		Volatile.Write(ref _pingSentMs, -1L);
		_reported = false;
	}

	private void Ack(long gen, long sentAt)
	{
		if (Interlocked.Read(in _generation) != gen)
		{
			return;
		}
		long num = _clock.ElapsedMilliseconds - sentAt;
		bool reported = _reported;
		_reported = false;
		Volatile.Write(ref _pingSentMs, -1L);
		if (!reported)
		{
			return;
		}
		try
		{
			_onRecovered?.Invoke(TimeSpan.FromMilliseconds(num));
		}
		catch
		{
		}
	}

	public void Dispose()
	{
		try
		{
			_cts.Cancel();
		}
		catch
		{
		}
	}
}
