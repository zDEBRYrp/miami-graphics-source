using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record BackupResultDto(bool Success, bool HadDirtyUpdate, bool VersionUnsupported, string? ErrorCode, string? ErrorMessage, IReadOnlyList<LockerProcessDto>? Lockers = null);
