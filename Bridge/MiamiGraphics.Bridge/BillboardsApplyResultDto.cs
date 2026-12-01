namespace MiamiGraphics.Bridge;

public sealed record BillboardsApplyResultDto(bool Success, string Status, string? Error, string? Message, string? InstalledAt, BillboardsReportDto? Report);
