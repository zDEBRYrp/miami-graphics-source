using System;

namespace MiamiGraphics.Bridge;

public sealed record PreviewFlagDto(string Prefix, string Reason, string? ModKind, string? ModId, string? ModName, string? CreatedBy, DateTime? CreatedAt);
