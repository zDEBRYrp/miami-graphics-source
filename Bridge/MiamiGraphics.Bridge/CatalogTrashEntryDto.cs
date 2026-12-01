using System;

namespace MiamiGraphics.Bridge;

public sealed record CatalogTrashEntryDto(long Id, string Kind, string ItemId, string ItemName, string? OwnerId, string OwnerName, string? PreviewUrl, string? MappingKind, string Reason, string RemovedBy, string RemovedByName, DateTime RemovedAt, DateTime? RestoredAt, string? RestoredBy);
