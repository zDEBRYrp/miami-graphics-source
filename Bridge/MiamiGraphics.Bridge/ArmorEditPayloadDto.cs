using System.Collections.Generic;

namespace MiamiGraphics.Bridge;

public sealed record ArmorEditPayloadDto(string Json, string BasePng, string? PaintGz, IReadOnlyDictionary<string, string> Images);
