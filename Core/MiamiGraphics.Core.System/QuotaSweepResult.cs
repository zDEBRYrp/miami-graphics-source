namespace MiamiGraphics.Core.System;

public sealed record QuotaSweepResult(long LimitBytes, long BeforeBytes, long AfterBytes, long FreedBytes, int DeletedEntries, long ProtectedBytes, bool StillOverLimit, string Reason = "freed");
