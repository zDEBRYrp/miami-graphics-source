using System;

namespace MiamiGraphics.Bridge;

public sealed record UserBuildDto(string Id, string HntCode, string Name, string? AuthorUserId, string AuthorUsername, string ReduxId, string GunpackId, string ReduxNameSnapshot, string GunpackNameSnapshot, string GunSlotsJson, string? ArmorJson, string? ArenaJson, string? MinimapJson, string? ReticleJson, string? SoundsJson, long DownloadCount, long ViewCount, DateTime? CreatedAt, DateTime? UpdatedAt, string? DevicesJson, decimal? Sensitivity, int? Dpi, string? Resolution, string? VideoUrl, string? SettingsXmlUrl, string Description, int? Tier, string Status, bool SubmittedForReview, string? ReviewedBy, DateTime? ReviewedAt, string? RejectReason, string? CoverUrl = null, string? Family = null, string? CategoryLabel = null, int? FpsAvg = null, int? MonitorHz = null, string? AdminNotes = null);
