namespace MiamiGraphics.Bridge;

public sealed record OtherTweakStatusDto(string Id, string State, bool Present, string? Detail, string? Level = null, bool ReduxFile = false);
