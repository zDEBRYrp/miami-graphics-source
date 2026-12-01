using System;
using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record UserMapDto(string Id, string OwnerId, string OwnerName, string Name, string BaseId, string? PreviewUrl, string Status, long DownloadCount, DateTime CreatedAt, DateTime UpdatedAt, JsonElement? Recipe = null);
