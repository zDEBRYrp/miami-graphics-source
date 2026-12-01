using System;

namespace MiamiGraphics.Core.CrashReports;

public sealed record CrashReportLimits
{
	public int PerSession { get; init; } = 5;

	public int PerDay { get; init; } = 15;

	public int MaxQueued { get; init; } = 20;

	public long MaxQueuedBytes { get; init; } = 1048576L;

	public int MaxAttempts { get; init; } = 6;

	public TimeSpan MaxAge { get; init; } = TimeSpan.FromDays(7.0);
}
