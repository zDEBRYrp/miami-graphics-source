using System;

namespace MiamiGraphics.Bridge;

public sealed record FirePlayerWorkDto(string Id, string OwnerId, string OwnerName, string Name, string Fire, long DownloadCount, DateTime CreatedAt);
