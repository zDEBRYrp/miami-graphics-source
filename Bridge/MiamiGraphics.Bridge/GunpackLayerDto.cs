using System;

namespace MiamiGraphics.Bridge;

public sealed record GunpackLayerDto(string PackId, string? Name, bool IsBase, int VisibleGuns, int TotalGuns, DateTime InstalledAt);
