using System;

namespace MiamiGraphics.Bridge;

public sealed record CustomRoadsStatusDto(bool Installed, bool Registered, string? Name, string? WorkId, string? LookJson, DateTime? InstalledAt, int Packs, long Bytes, bool RoadPackInstalled, string? RoadPackName, bool InventoryCached, bool Building);
