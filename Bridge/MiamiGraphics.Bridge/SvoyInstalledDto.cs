using System;

namespace MiamiGraphics.Bridge;

public sealed record SvoyInstalledDto(string ReduxId, string Name, string RecipeJson, DateTime InstalledAt);
