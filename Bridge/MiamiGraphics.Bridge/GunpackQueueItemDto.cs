using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunpackQueueItemDto(string TempId, GunpackDto Metadata, string SourceDlcRpfPath, string TempWorkDir, bool UploadToR2, string Status, int? Percent, string? CurrentPhase, string? ErrorMessage, DateTime AddedAt, List<string>? Warnings = null);
