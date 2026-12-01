namespace MiamiGraphics.Bridge;

public sealed record GtaPresetUploadRequestDto(string SourceXmlPath, string Name, string Description, string Author, int? ExpectedFpsLow, int? ExpectedFpsHigh, string? BaselineHwLabel, bool IsTournament, int ViewerPriority, string Status);
