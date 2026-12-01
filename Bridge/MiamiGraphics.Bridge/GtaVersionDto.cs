using System;

namespace MiamiGraphics.Bridge;

public sealed record GtaVersionDto(string ExeVersion, long UpdateRpfSize, string UpdateRpfSha256, string CleanUpdateUrl, string Notes, DateTime CreatedAt, DateTime UpdatedAt, long? GunsRpfSize = null, string? GunsRpfSha256 = null);
