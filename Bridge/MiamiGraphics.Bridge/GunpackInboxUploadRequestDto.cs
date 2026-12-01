namespace MiamiGraphics.Bridge;

public sealed record GunpackInboxUploadRequestDto(string Id, string Name, string? Author = null, string? AuthorLink = null, string? Description = null, string? CoverKey = null, bool Hidden = false);
