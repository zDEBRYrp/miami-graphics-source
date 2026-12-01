namespace MiamiGraphics.Bridge;

public sealed record ServerStatusDto(bool Reachable, bool Provisioned, string Message);
