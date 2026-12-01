using System;

namespace MiamiGraphics.Bridge;

public sealed record PlayerWorkMineDto(string Id, string Name, string? Source, long DownloadCount, DateTime UpdatedAt);
