using System;

namespace MiamiGraphics.Bridge;

public sealed record InstallHistoryEntryDto(string UserId, string ReduxId, string Name, string Author, string? PreviewUrl, DateTime InstalledAt);
