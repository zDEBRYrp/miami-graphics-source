namespace MiamiGraphics.Shell.Services;

public sealed record VerifyReport(bool Ok, int StateGunsCount, bool TargetDlcExists, bool RpfPresentInDlc, string? StateSha, string? ActualSha, string Summary);
