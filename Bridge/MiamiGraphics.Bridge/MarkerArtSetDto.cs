namespace MiamiGraphics.Bridge;

public sealed record MarkerArtSetDto(MarkerArtFrameDto? Arrow = null, MarkerArtFrameDto? Level = null, MarkerArtFrameDto? Higher = null, MarkerArtFrameDto? Lower = null, MarkerArtFrameDto? Pointer = null, MarkerArtFrameDto? North = null, string? Error = null, string? Notes = null);
