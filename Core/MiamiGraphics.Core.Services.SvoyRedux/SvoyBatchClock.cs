using System;
using System.Threading;

namespace MiamiGraphics.Core.Services.SvoyRedux;

public sealed class SvoyBatchClock
{
	public static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(10.0);

	public static readonly TimeSpan HardLimit = TimeSpan.FromHours(2.0);

	private readonly Func<DateTime> _now;

	private long _lastTicks;

	public DateTime StartedAt { get; }

	public DateTime LastActivity => new DateTime(Interlocked.Read(in _lastTicks), DateTimeKind.Utc);

	public SvoyBatchClock(Func<DateTime>? now = null)
	{
		_now = now ?? ((Func<DateTime>)(() => DateTime.UtcNow));
		StartedAt = _now();
		_lastTicks = StartedAt.Ticks;
	}

	public void Touch()
	{
		Interlocked.Exchange(ref _lastTicks, _now().Ticks);
	}

	public string? Expired(TimeSpan? idle = null, TimeSpan? hard = null)
	{
		DateTime dateTime = _now();
		if (dateTime - LastActivity >= (idle ?? IdleLimit))
		{
			return "idle";
		}
		if (dateTime - StartedAt >= (hard ?? HardLimit))
		{
			return "limit";
		}
		return null;
	}

	public static bool WindowGaveUp(DateTime installStartedAt, DateTime? lastFinishAt)
	{
		if (lastFinishAt.HasValue)
		{
			DateTime valueOrDefault = lastFinishAt.GetValueOrDefault();
			return valueOrDefault >= installStartedAt;
		}
		return false;
	}
}
