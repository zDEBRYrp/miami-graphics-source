using System;

namespace MiamiGraphics.Core.CrashReports;

public sealed record CrashReportLimits
{
	public int PerSession { get; set; } = 5;

	public int PerDay { get; set; } = 15;

	public int MaxQueued { get; set; } = 20;

	public long MaxQueuedBytes { get; set; } = 1048576L;

	public int MaxAttempts { get; set; } = 6;

	public TimeSpan MaxAge { get; set; } = TimeSpan.FromDays(7.0);
}
