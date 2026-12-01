using System.Text.Json;

namespace MiamiGraphics.Bridge;

public sealed record BridgeRequest(string Id, string Command, JsonElement? Payload);
