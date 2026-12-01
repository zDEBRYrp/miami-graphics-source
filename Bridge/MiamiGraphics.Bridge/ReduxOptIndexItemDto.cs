using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ReduxOptIndexItemDto(string VersionId, string ReduxId, int Slot, string? Label, List<string> Paths);
