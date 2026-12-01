using System;
using System.Collections.Generic;

namespace MiamiGraphics.Core.RestorePoints;

public sealed record RestorePointInfo(string Id, DateTime CreatedAtUtc, string Reason, string? Label, string GameRoot, bool Pinned, List<RestorePointFileInfo> Files, long LogicalBytes, long UniqueBytes);
