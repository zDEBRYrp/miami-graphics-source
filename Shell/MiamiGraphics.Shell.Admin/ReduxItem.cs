using System;
using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class ReduxItem
{
	public string Id { get; set; } = string.Empty;

	public string Name { get; set; } = string.Empty;

	public string Author { get; set; } = string.Empty;

	public string AuthorLink { get; set; } = string.Empty;

	public string Description { get; set; } = string.Empty;

	public string VideoUrl { get; set; } = string.Empty;

	public string PreviewUrl { get; set; } = string.Empty;

	public List<string> GalleryUrls { get; set; } = new List<string>();

	public R2UrlsLocal? R2Urls { get; set; }

	public long PatchSizeBytes { get; set; }

	public string PatchSha256 { get; set; } = string.Empty;

	public string TargetGtaVersion { get; set; } = string.Empty;

	public List<string> SupportedServers { get; set; } = new List<string>();

	public bool IsVerified { get; set; }

	public bool TagNew { get; set; }

	public bool TagBest { get; set; }

	public bool ArmorStandaloneInstallHidden { get; set; }

	public List<string>? CoverRisk { get; set; }

	public Dictionary<string, ReduxComponentInfo> Components { get; set; } = new Dictionary<string, ReduxComponentInfo>();

	public Dictionary<string, string> ComponentScreenshots { get; set; } = new Dictionary<string, string>();

	public Dictionary<string, List<string>> ComponentGallery { get; set; } = new Dictionary<string, List<string>>();

	public Dictionary<string, Dictionary<string, string>> ComponentVariants { get; set; } = new Dictionary<string, Dictionary<string, string>>();

	public DateTime UploadedAt { get; set; }

	public string UploadedBy { get; set; } = string.Empty;

	public string Status { get; set; } = "published";

	public int ViewerPriority { get; set; }

	public long DownloadCount { get; set; }
}
