namespace MiamiGraphics.Core.System;

public sealed record QuotaReservation(bool Ok, long NeedBytes, long UsedBytes, long LimitBytes, long ProtectedBytes, long ShortfallBytes, string? Message);
