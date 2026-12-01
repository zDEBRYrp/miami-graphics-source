using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record BillboardsStateDto(string? Draft, bool Installed, string? InstalledProject, string? InstalledAt, bool Applied, bool Stale, List<string> ConflictPlaces, Dictionary<string, string> Images, string? Edition, BillboardsReportDto? LastReport, string? InstalledWorkId = null, string? InstalledWorkName = null);
