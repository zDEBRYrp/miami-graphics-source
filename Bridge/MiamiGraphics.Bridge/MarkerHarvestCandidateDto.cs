namespace MiamiGraphics.Bridge;

public sealed record MarkerHarvestCandidateDto(string Key, string SourceType, string SourceId, string SourceName, string Author, bool ArrowOwn, bool GroupOwn, bool PointerOwn, string? DuplicateOf, string? ArrowUrl, string? LevelUrl, string? HigherUrl, string? PointerUrl, bool Suggested, bool Published, bool NeedsYtd = false, string[]? YtdCells = null);
