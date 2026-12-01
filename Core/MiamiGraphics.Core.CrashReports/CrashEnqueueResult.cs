namespace MiamiGraphics.Core.CrashReports;

public enum CrashEnqueueResult
{
	Queued,
	Duplicate,
	SessionLimit,
	DayLimit,
	Disabled,
	Failed
}
