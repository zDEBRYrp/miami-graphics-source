namespace MiamiGraphics.Core.Update;

public sealed record SignedRelease(string Kid, string Channel, string Version, long Sequence, bool Required, string InstallerSha256, long? InstallerSize, string? InstallerAdminSha256, long? InstallerAdminSize, string? ManifestSha256, string? PayloadSha256, string? PublishedAt);
