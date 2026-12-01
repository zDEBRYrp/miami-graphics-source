using System;
using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class ArmorLibraryItem
{
	public string Id { get; set; } = string.Empty;

	public string Name { get; set; } = string.Empty;

	public string Author { get; set; } = string.Empty;

	public string AuthorLink { get; set; } = string.Empty;

	public string Description { get; set; } = string.Empty;

	public string GlbUrl { get; set; } = string.Empty;

	public string ArmorRpfUrl { get; set; } = string.Empty;

	public string InternalPath { get; set; } = string.Empty;

	public string UploadedBy { get; set; } = string.Empty;

	public DateTime UploadedAt { get; set; } = DateTime.UtcNow;

	public string Status { get; set; } = "published";

	public bool IsVerified { get; set; }

	public long DownloadCount { get; set; }

	public int ViewerPriority { get; set; }

	public List<string>? SupportedServers { get; set; }

	public string? ArmorRpfUrlMajestic { get; set; }

	public string? InternalPathMajestic { get; set; }

	public string? ArmorRpfUrlGta5Rp { get; set; }

	public string? InternalPathGta5Rp { get; set; }

	public string? ArmorRpfSha256 { get; set; }

	public string? ArmorRpfSha256Majestic { get; set; }

	public string? ArmorRpfSha256Gta5Rp { get; set; }

	public string? PreviewUrl { get; set; }

	public List<string>? PreviewVariants { get; set; }

	public bool HasMale { get; set; } = true;

	public bool HasFemale { get; set; } = true;
}
