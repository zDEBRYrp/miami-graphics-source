using System;

namespace MiamiGraphics.Bridge;

public sealed record InteriorInstalledDto(string Kind, string Name, DateTime InstalledAt, string? DesignHash);
