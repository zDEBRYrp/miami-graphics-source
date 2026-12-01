using System;
using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record ClimbPlayerWorkDto(string Id, string OwnerId, string OwnerName, string Name, JsonElement? Preview, long DownloadCount, DateTime CreatedAt);
