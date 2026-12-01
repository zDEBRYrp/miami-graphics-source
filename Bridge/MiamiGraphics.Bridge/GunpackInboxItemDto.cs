using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunpackInboxItemDto(string Id, string Status, string SourceKind, string SourceUrl, string SourcePath, string FolderName, string SuggestedName, string SuggestedAuthor, string DiscordUserId, string DiscordUserName, string? DiscordMessageUrl, long SizeBytes, string Sha256, List<GunpackInboxCoverDto> Covers, string? TakenBy, DateTime? TakenAt, string? ProcessedBy, DateTime? ProcessedAt, string? GunpackId, string? RejectReason, string? ErrorMessage, DateTime CreatedAt);
