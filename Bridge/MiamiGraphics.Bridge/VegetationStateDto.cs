namespace MiamiGraphics.Bridge;

public sealed record VegetationStateDto(string Game, string Index, string? Fingerprint, VegetationInstalledDto? Installed, bool Registered, bool Stale, bool Rebuilding, string? Draft, VegetationConflictsDto Conflicts, string Host);
