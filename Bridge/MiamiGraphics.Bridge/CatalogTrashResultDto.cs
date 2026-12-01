namespace MiamiGraphics.Bridge;

public sealed record CatalogTrashResultDto(bool Ok, string? Error, long? TrashId = null, string? Result = null, int Restored = 0, int Failed = 0);
