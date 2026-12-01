namespace MiamiGraphics.Core.CrashReports;

public static class CrashSendOutcomes
{
	public static CrashSendOutcome FromHttpStatus(int status)
	{
		if (status >= 400)
		{
			if (status < 500)
			{
				if (status == 404 || status == 408 || status == 429)
				{
					return CrashSendOutcome.Retry;
				}
				return CrashSendOutcome.Rejected;
			}
		}
		else if (status >= 200 && status < 300)
		{
			return CrashSendOutcome.Sent;
		}
		return CrashSendOutcome.Retry;
	}
}
