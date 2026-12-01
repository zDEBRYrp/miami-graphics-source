using System;

namespace MiamiGraphics.Bridge;

public sealed record GtaPresetDto(string Id, string Name, string Description, string Author, string XmlUrl, long XmlSizeBytes, string XmlSha256, int? ExpectedFpsLow, int? ExpectedFpsHigh, string? BaselineHwLabel, int ComputedGainPercent, string CpuBias, bool IsTournament, string Status, int ViewerPriority, long DownloadCount, string UploadedBy, DateTime UploadedAt, DateTime UpdatedAt);
