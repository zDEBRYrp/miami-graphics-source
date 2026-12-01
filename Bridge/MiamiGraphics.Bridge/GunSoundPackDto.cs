using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record GunSoundPackDto(string Id, string OwnerId, string OwnerName, string Name, string Description, Dictionary<string, GunSoundPackItemDto> Items, string Status, bool HasUserAudio, long DownloadCount, int LikeCount, int ReportCount, string CreatedAt, string? PublishedAt);
