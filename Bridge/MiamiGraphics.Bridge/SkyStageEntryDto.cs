using System;

namespace MiamiGraphics.Bridge;

public sealed record SkyStageEntryDto(int Slot, Guid VersionId, string Label, string? Pack, bool HasThumb, string? Notes, string? Error);
