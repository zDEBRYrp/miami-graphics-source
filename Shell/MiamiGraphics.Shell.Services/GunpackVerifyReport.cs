namespace MiamiGraphics.Shell.Services;

public sealed record GunpackVerifyReport(bool Ok, bool TargetDlcExists, bool RpfPresentInDlc, string? StateSha, string? ActualSha, string Summary);
