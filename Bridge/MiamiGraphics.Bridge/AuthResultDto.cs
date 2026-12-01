namespace MiamiGraphics.Bridge;

public sealed record AuthResultDto(string Token, string Role, string? Username, bool Tester);
