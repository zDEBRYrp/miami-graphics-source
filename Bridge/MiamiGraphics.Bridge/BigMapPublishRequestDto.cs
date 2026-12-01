using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record BigMapPublishRequestDto(string SourcePath, string Name, string Author, string AuthorLink, string Description, List<string> SupportedServers, List<string> PhotoPaths, string? VideoUrl = null, string? ExistingId = null, string? Status = null);
