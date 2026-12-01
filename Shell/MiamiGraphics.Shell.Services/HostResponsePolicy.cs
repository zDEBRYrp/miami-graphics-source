using System;
using System.Net.Http.Headers;

namespace MiamiGraphics.Shell.Services;

internal static class HostResponsePolicy
{
	public static readonly TimeSpan BaseBusyDelay = TimeSpan.FromSeconds(1.0);

	public static readonly TimeSpan MinBusyDelay = TimeSpan.FromMilliseconds(500.0);

	public static bool IsBusy(int status)
	{
		if (status == 408 || status == 429)
		{
			return true;
		}
		return false;
	}

	public static bool IsGone(int status)
	{
		if (status == 404 || status == 410)
		{
			return true;
		}
		return false;
	}

	public static bool ShouldTryAlternateHost(int? status)
	{
		if (status.HasValue && !(status >= 500) && status != 404)
		{
			return IsBusy(status.Value);
		}
		return true;
	}

	public static bool IsConnectionLimitedNode(string? host)
	{
		if (host != null)
		{
			if (!host.Equals("ru.miamigraphicsstorage.uk", StringComparison.OrdinalIgnoreCase) && !host.Equals("eu.miamigraphicsstorage.uk", StringComparison.OrdinalIgnoreCase))
			{
				return host.Equals("api.miamigraphicsstorage.uk", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}

	public static TimeSpan? BusyRetryDelay(RetryConditionHeaderValue? retryAfter, int attempt, DateTimeOffset now, TimeSpan max, double jitter01)
	{
		TimeSpan? timeSpan = null;
		TimeSpan? timeSpan2 = retryAfter?.Delta;
		if (timeSpan2.HasValue)
		{
			TimeSpan valueOrDefault = timeSpan2.GetValueOrDefault();
			timeSpan = valueOrDefault;
		}
		else
		{
			DateTimeOffset? dateTimeOffset = retryAfter?.Date;
			if (dateTimeOffset.HasValue)
			{
				DateTimeOffset valueOrDefault2 = dateTimeOffset.GetValueOrDefault();
				timeSpan = valueOrDefault2 - now;
			}
		}
		if (timeSpan.HasValue)
		{
			TimeSpan valueOrDefault3 = timeSpan.GetValueOrDefault();
			if (valueOrDefault3 > max)
			{
				return null;
			}
			return (valueOrDefault3 < MinBusyDelay) ? MinBusyDelay : valueOrDefault3;
		}
		TimeSpan timeSpan3 = TimeSpan.FromMilliseconds(BaseBusyDelay.TotalMilliseconds * Math.Pow(2.0, Math.Clamp(attempt, 1, 8) - 1) * (1.0 + 0.5 * Math.Clamp(jitter01, 0.0, 1.0)));
		return (timeSpan3 > max) ? max : timeSpan3;
	}
}
