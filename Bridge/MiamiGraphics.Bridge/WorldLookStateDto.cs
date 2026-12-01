using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record WorldLookStateDto(string Kind, string Game, string? Message, IReadOnlyList<WorldLookTargetDto> Targets, WorldLookInstalledDto? Installed);
