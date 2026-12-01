using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record InteriorListItemDto(string Id, string Mlo, string Category, string? Pack, int Places, List<string> Featured, bool Ready, InteriorInstalledDto? Installed);
