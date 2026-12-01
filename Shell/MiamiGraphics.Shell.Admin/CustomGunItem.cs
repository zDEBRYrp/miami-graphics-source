using System;

namespace MiamiGraphics.Shell.Admin;

public sealed class CustomGunItem
{
	public string Id { get; set; } = string.Empty;

	public string OwnerId { get; set; } = string.Empty;

	public string OwnerName { get; set; } = string.Empty;

	public string BaseName { get; set; } = string.Empty;

	public string WeaponPrefix { get; set; } = string.Empty;

	public string InternalName { get; set; } = string.Empty;

	public string DisplayName { get; set; } = string.Empty;

	public string Description { get; set; } = string.Empty;

	public string Category { get; set; } = "assault";

	public string? GlbUrl { get; set; }

	public string? PreviewUrl { get; set; }

	public string? FilesUrl { get; set; }

	public string? FilesSha256 { get; set; }

	public string Status { get; set; } = "saved";

	public bool SubmittedForReview { get; set; }

	public string? ReviewedBy { get; set; }

	public DateTime? ReviewedAt { get; set; }

	public string? RejectReason { get; set; }

	public long DownloadCount { get; set; }

	public DateTime CreatedAt { get; set; }

	public DateTime UpdatedAt { get; set; }

	public string? UserGunpackId { get; set; }
}
