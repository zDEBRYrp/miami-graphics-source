namespace MiamiGraphics.Bridge;

public sealed record Dlss5StatusDto(bool Installed, bool HasNrDll, string? FeedVersion, string? ConsumerAddon, string? NrDllSource = null);
