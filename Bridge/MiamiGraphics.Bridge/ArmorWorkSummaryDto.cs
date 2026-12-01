using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ArmorWorkSummaryDto(string Id, string Name, string UpdatedAt, string? CoverUrl, IReadOnlyList<string> Genders, bool Installed, string? PublishedId, string OriginTitle, string? OriginKind = null, string? OriginId = null);
