namespace MiamiGraphics.Core.StockReset;

public sealed record StockManifestLookup(StockManifestStatus Status, StockManifest? Manifest, string? Source, string? Error);
