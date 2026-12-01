using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record FxInstalledDto(string DocHash, string Doc, long At, IReadOnlyList<string> Parts, string Status, IReadOnlyList<string> DriftParts, int DriftWeapons, string? GameBuild);
