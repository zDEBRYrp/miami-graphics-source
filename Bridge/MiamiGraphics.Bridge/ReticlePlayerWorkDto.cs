using System;

namespace MiamiGraphics.Bridge;

public sealed record ReticlePlayerWorkDto(string Id, string OwnerId, string OwnerName, string Name, ReticleSpecDto Spec, long DownloadCount, DateTime CreatedAt);
