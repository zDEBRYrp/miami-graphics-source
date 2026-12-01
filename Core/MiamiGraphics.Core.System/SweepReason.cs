namespace MiamiGraphics.Core.System;

public static class SweepReason
{
	public const string UnderLimit = "under_limit";

	public const string Freed = "freed";

	public const string NoVictims = "no_victims";

	public const string DeleteFailed = "delete_failed";

	public const string ProtectedOverLimit = "protected_over_limit";

	public const string Busy = "busy";

	public const string Concurrent = "concurrent";

	public const string Error = "error";
}
