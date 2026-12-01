using System;
using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class BigMapItem
{
	public string Id { get; set; } = string.Empty;

	public string Name { get; set; } = string.Empty;

	public string Author { get; set; } = string.Empty;

	public string AuthorLink { get; set; } = string.Empty;

	public string Description { get; set; } = string.Empty;

	public string PreviewUrl { get; set; } = string.Empty;

	public List<string> GalleryUrls { get; set; } = new List<string>();

	public string VideoUrl { get; set; } = string.Empty;

	public List<string> SupportedServers { get; set; } = new List<string> { "majestic" };

	public string PackageUrl { get; set; } = string.Empty;

	public string PackageSha256 { get; set; } = string.Empty;

	public long SizeBytes { get; set; }

	public string PackFormat { get; set; } = "A";

	public string UploadedBy { get; set; } = string.Empty;

	public DateTime UploadedAt { get; set; }

	public string Status { get; set; } = "published";

	public bool IsVerified { get; set; }

	public long DownloadCount { get; set; }

	public int ViewerPriority { get; set; }
}
