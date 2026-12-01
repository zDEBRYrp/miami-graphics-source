namespace MiamiGraphics.Bridge;

public sealed record FxKillImportDto(object? Fx, int? DurationMs, string? Source, int Dropped, string? DurationSkipped, bool EmptyFlash, string? Error);
