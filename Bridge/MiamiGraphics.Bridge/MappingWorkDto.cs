using System;
using System.Collections.Generic;
using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record MappingWorkDto(string Id, string Kind, string OwnerId, string OwnerName, string Name, string? PreviewUrl, string Status, long DownloadCount, DateTime CreatedAt, DateTime UpdatedAt, JsonElement? Recipe = null, IReadOnlyList<string>? Sites = null, IReadOnlyDictionary<string, string>? SitePreviews = null)
{
    public JsonElement? Recipe { get; set; } = Recipe;
}
