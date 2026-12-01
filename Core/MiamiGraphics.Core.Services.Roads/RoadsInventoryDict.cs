using System.Collections.Generic;

namespace MiamiGraphics.Core.Services.Roads;

public sealed record RoadsInventoryDict(string Name, string Path, long Bytes, IReadOnlyList<RoadsInventorySheet> Sheets);
