using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record MarkerPresetDto(string Id, string Kind, string Name, string SourceType, string? SourceId, string SourceName, string Author, string PreviewUrl, Dictionary<string, string>? PreviewVariants = null, MarkerFxDto? Defaults = null, int Sort = 0, bool HasArrow = true, bool HasGroup = true, bool HasPointer = true);
