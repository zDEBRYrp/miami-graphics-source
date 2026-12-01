using System;

namespace MiamiGraphics.Bridge;

public sealed record CustomGunDto(string Id, string OwnerId, string OwnerName, string BaseName, string WeaponPrefix, string InternalName, string DisplayName, string Description, string Category, string? GlbUrl, string? PreviewUrl, long DownloadCount, DateTime CreatedAt, DateTime UpdatedAt, bool Mine, string Status, bool SubmittedForReview, DateTime? ReviewedAt, string? RejectReason, string? UserGunpackId = null);
