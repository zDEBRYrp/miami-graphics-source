using System;

namespace MiamiGraphics.Bridge;

public sealed record BackupStatusDto(bool ManifestExists, bool CleanUpdatePresent, bool CleanDlcPresent, bool SnapshotUpdatePresent, bool SnapshotDlcPresent, DateTime? LastBackupAt, string? KnownExeVersion);
