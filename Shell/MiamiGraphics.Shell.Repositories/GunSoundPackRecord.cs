using System;
using System.Collections.Generic;

namespace MiamiGraphics.Shell.Repositories;

public sealed record GunSoundPackRecord(string Id, string OwnerId, string OwnerName, string Name, string Description, IReadOnlyDictionary<string, GunSoundPackItem> Items, string Status, bool HasUserAudio, long DownloadCount, int LikeCount, int ReportCount, DateTime CreatedAt, DateTime UpdatedAt, DateTime? PublishedAt);
