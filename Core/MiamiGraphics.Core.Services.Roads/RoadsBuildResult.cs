using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Roads;

public sealed record RoadsBuildResult(IReadOnlyList<string> Packs, string Key, int Dicts, int Sheets, long Bytes, bool FromCache);
