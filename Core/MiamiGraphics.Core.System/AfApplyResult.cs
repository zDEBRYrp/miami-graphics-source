namespace MiamiGraphics.Core.System;

public sealed record AfApplyResult(bool Handled, bool Success, string Vendor, string? Error);
