using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ArenaStateDto(bool BaseReady, string? BaseUrl, bool Installed, string? Draft, string? InstalledRecipe, string? InstalledAt, Dictionary<string, string> Images, string? InstalledWorkId = null, string? InstalledWorkName = null);
