using System.Collections.Generic;

namespace MiamiGraphics.Core.System;

public sealed record BackupResult(bool Success, bool HadDirtyUpdate, bool VersionUnsupported, string? ErrorCode, string? ErrorMessage, IReadOnlyList<FileLockDetector.LockerProcess>? Lockers = null);
