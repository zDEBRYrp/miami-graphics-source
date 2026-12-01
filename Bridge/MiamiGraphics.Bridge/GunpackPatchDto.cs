using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunpackPatchDto(string? Name = null, string? Author = null, string? AuthorLink = null, string? Description = null, string? Status = null, bool? IsVerified = null, int? ViewerPriority = null, string? CoverKind = null, string? CoverUrl = null, List<string>? GalleryUrls = null, string? Notes = null, string? ReleaseAt = null);
