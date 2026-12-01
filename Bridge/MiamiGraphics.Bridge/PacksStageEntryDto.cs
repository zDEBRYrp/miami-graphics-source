using System;
using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record PacksStageEntryDto(int Slot, Guid VersionId, string Label, string[]? Packs, List<string> ThumbTodo, string? Notes, string? Error);
