namespace MiamiGraphics.Bridge;

public sealed record SelectedGunsVerifyReportDto(bool Ok, int StateGunsCount, bool TargetDlcExists, bool RpfPresentInDlc, string? StateSha, string? ActualSha, string Summary);
