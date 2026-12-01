namespace MiamiGraphics.Bridge;

public sealed record GunpackVerifyReportDto(bool Ok, bool TargetDlcExists, bool RpfPresentInDlc, string? StateSha, string? ActualSha, string Summary);
