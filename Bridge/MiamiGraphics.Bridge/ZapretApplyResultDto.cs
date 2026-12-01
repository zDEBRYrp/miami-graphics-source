namespace MiamiGraphics.Bridge;

public sealed record ZapretApplyResultDto(bool Success, string? ErrorMessage, int DomainLinesAdded, int IpsetLinesAdded, string? ListsDir);
