using System;
using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record PlayerWorkDto(string Id, string Kind, string OwnerId, string OwnerName, string Name, JsonElement? Preview, long DownloadCount, DateTime CreatedAt, DateTime UpdatedAt);
