using System;

namespace MiamiGraphics.Bridge;

public sealed record ReticleWorkDto(string Id, string Name, ReticleSpecDto Spec, DateTime CreatedAt, DateTime UpdatedAt, bool Published, string? PublishedId, long Installs, string? SourceAuthor);
