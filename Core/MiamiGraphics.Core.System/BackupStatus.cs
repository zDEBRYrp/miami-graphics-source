using System;

namespace MiamiGraphics.Core.System;

public sealed record BackupStatus(bool ManifestExists, bool CleanUpdatePresent, bool CleanDlcPresent, bool SnapshotUpdatePresent, bool SnapshotDlcPresent, DateTime? LastBackupAt, string? KnownExeVersion);
