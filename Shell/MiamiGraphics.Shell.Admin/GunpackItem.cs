using System;
using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class GunpackItem
{
	public string Id { get; set; } = string.Empty;

	public string Name { get; set; } = string.Empty;

	public string Author { get; set; } = string.Empty;

	public string AuthorLink { get; set; } = string.Empty;

	public string Description { get; set; } = string.Empty;

	public string Kind { get; set; } = "standard";

	public bool IsAnimated => GunpackKinds.IsAnimated(Kind);

	public string WeaponsRpfUrl { get; set; } = string.Empty;

	public long WeaponsRpfSize { get; set; }

	public string WeaponsRpfSha256 { get; set; } = string.Empty;

	public string? AnimBundleUrl { get; set; }

	public long? AnimBundleSize { get; set; }

	public string? AnimBundleSha256 { get; set; }

	public DateTime? ReleaseAt { get; set; }

	public string? PackZipUrl { get; set; }

	public long? PackZipSize { get; set; }

	public string? PackZipSha256 { get; set; }

	public string? ManifestUrl { get; set; }

	public string CoverKind { get; set; } = "image";

	public string? CoverUrl { get; set; }

	public string? CoverUrlOriginal { get; set; }

	public List<string> GalleryUrls { get; set; } = new List<string>();

	public string Status { get; set; } = "published";

	public bool IsVerified { get; set; }

	public int ViewerPriority { get; set; }

	public long DownloadCount { get; set; }

	public DateTime UploadedAt { get; set; }

	public string UploadedBy { get; set; } = string.Empty;

	public DateTime UpdatedAt { get; set; }

	public string? Notes { get; set; }
}
