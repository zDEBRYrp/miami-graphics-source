using System;
using System.Collections.Generic;

namespace MiamiGraphics.Shell.Admin;

public sealed class GunpackInboxItem
{
	public Guid Id { get; set; }

	public string Status { get; set; } = "new";

	public string SourceKind { get; set; } = string.Empty;

	public string SourceUrl { get; set; } = string.Empty;

	public string SourcePath { get; set; } = string.Empty;

	public string FileName { get; set; } = "dlc.rpf";

	public string FolderName { get; set; } = string.Empty;

	public string SuggestedName { get; set; } = string.Empty;

	public string RequestName { get; set; } = string.Empty;

	public string DiscordUserId { get; set; } = string.Empty;

	public string DiscordUserName { get; set; } = string.Empty;

	public string DiscordGuildId { get; set; } = string.Empty;

	public string DiscordChannelId { get; set; } = string.Empty;

	public string DiscordMessageId { get; set; } = string.Empty;

	public string? DiscordThreadId { get; set; }

	public long SizeBytes { get; set; }

	public string Sha256 { get; set; } = string.Empty;

	public string R2Bucket { get; set; } = string.Empty;

	public string R2Key { get; set; } = string.Empty;

	public List<GunpackInboxCover> CoverCandidates { get; set; } = new List<GunpackInboxCover>();

	public string? TakenBy { get; set; }

	public DateTime? TakenAt { get; set; }

	public string? ProcessedBy { get; set; }

	public DateTime? ProcessedAt { get; set; }

	public Guid? GunpackId { get; set; }

	public string? RejectReason { get; set; }

	public string? ErrorMessage { get; set; }

	public DateTime CreatedAt { get; set; }

	public DateTime UpdatedAt { get; set; }
}
