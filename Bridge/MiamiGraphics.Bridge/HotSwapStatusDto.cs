namespace MiamiGraphics.Bridge;

public sealed record HotSwapStatusDto(bool Enabled, bool Supported, bool Frozen, bool Armed, bool AgentAlive, string? ImageRoot = null, string? Note = null, int Method = 1, bool ManualTrigger = false, bool Stale = false, string? StaleNote = null, string? StaleAtUtc = null, bool ManualWaiting = false, string Platform = "unknown", bool HasInstalledMods = false, string? WipedBuildId = null, string? WipedBuildName = null, string? StaleFile = null);
