namespace MiamiGraphics.Bridge;

public sealed record BridgeResponse(string Id, bool Ok, object? Data, string? Error);
