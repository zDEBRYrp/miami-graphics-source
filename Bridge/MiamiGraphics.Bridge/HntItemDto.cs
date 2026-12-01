using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record HntItemDto(string Kind, string? Id, string? Name, JsonElement? Data = null);
