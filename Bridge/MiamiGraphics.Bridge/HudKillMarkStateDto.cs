namespace MiamiGraphics.Bridge;

public sealed record HudKillMarkStateDto(string? Design, bool InGame, bool OtherSign, bool GameRunning, bool Drift = false);
