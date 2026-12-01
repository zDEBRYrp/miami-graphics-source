using System;

namespace MiamiGraphics.Bridge;

public sealed record AppUpdateInfoDto(bool UpdateAvailable, bool Required, string CurrentVersion, string? LatestVersion, string? InstallerUrl, string? ReleaseNotes, long? SizeBytes, string? Sha256, DateTime? PublishedAt, string? ErrorMessage = null);
