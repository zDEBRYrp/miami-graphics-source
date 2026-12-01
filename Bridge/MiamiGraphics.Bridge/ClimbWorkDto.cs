using System;
using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record ClimbWorkDto(string Id, string Name, JsonElement Design, DateTime CreatedAt, DateTime UpdatedAt, bool Published, string? PublishedId, long Installs, string? SourceAuthor);
