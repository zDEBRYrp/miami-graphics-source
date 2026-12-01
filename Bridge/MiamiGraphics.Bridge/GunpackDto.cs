using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunpackDto(string Id, string Name, string? Author, string? AuthorLink, string? Description, string WeaponsRpfUrl, long WeaponsRpfSize, string WeaponsRpfSha256, string? PackZipUrl, long? PackZipSize, string? PackZipSha256, string? ManifestUrl, string CoverKind, string? CoverUrl, List<string> GalleryUrls, string Status, bool IsVerified, int ViewerPriority, long DownloadCount, DateTime UploadedAt, string? UploadedBy, DateTime UpdatedAt, string? Notes, string Kind = "standard", string? AnimBundleUrl = null, long? AnimBundleSize = null, string? AnimBundleSha256 = null, DateTime? ReleaseAt = null);
