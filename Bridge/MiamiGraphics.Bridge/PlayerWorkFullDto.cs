using System;
using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record PlayerWorkFullDto(string Id, string Kind, string OwnerId, string OwnerName, string Name, JsonElement Recipe, long DownloadCount, DateTime CreatedAt);
