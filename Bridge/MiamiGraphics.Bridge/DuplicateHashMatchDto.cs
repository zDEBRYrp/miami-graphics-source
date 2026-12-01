using System;

namespace MiamiGraphics.Bridge;

public sealed record DuplicateHashMatchDto(string ReduxId, string ReduxName, Guid VersionId, int Slot, string Label);
